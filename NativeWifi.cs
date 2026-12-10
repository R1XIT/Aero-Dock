using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Xml.Linq;

namespace AeroDock
{
    internal sealed class WifiNetwork
    {
        internal Guid InterfaceId;
        internal string Adapter, Name, Profile;
        internal byte[] Ssid;
        internal bool Connected, Connectable, Security;
        internal uint Signal, Authentication, Cipher, BssType;

        internal bool NeedsPassword { get { return Security && String.IsNullOrEmpty(Profile); } }
        internal bool Supported
        {
            get
            {
                if (!Connectable) return false;
                if (!String.IsNullOrEmpty(Profile)) return true;
                if (Ssid.Length == 0) return false;
                if (!Security) return true;
                return BssType == 1 && ((Cipher == 4 && Authentication == 9) ||
                    ((Cipher == 2 || Cipher == 4) && (Authentication == 4 || Authentication == 7)));
            }
        }
    }

    internal sealed class WifiSnapshot
    {
        internal WifiNetwork[] Networks = new WifiNetwork[0];
        internal string Message;
        internal bool CanScan;
    }

    internal static class NativeWifi
    {
        private const uint AcmSource = 8, ScanComplete = 7, ScanFailed = 8, ConnectionComplete = 10;
        private const uint ConnectedFlag = 1, ProfileFlag = 2;
        private const uint ProfileMode = 0, TemporaryProfileMode = 1, OpenDiscoveryMode = 3;
        private const uint AccessDenied = 5, ServiceNotActive = 1062, PowerStateInvalid = 0x80342002;

        internal static WifiSnapshot List(bool scan)
        {
            var snapshot = new WifiSnapshot();
            try
            {
                using (var session = new Session())
                {
                    var interfaces = ReadInterfaces(session.Handle);
                    if (interfaces.Count == 0)
                    {
                        snapshot.Message = "Адаптер Wi-Fi не найден";
                        return snapshot;
                    }
                    if (scan) Scan(session, interfaces);
                    var networks = new List<WifiNetwork>();
                    uint error = 0;
                    foreach (var adapter in interfaces)
                    {
                        uint result = ReadNetworks(session.Handle, adapter, networks);
                        snapshot.CanScan |= result == 0;
                        if (result != 0 && (error == 0 || result == AccessDenied)) error = result;
                    }
                    snapshot.Networks = networks.OrderByDescending(n => n.Connected).ThenByDescending(n => n.Signal)
                        .ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
                    if (networks.Count == 0)
                        snapshot.Message = snapshot.CanScan ? "Доступные сети не найдены" : DiscoveryError(error);
                }
            }
            catch (Win32Exception ex) { snapshot.Message = DiscoveryError(unchecked((uint)ex.NativeErrorCode)); }
            catch (DllNotFoundException) { snapshot.Message = "Wi-Fi недоступен в этой системе"; }
            return snapshot;
        }

        internal static string Connect(WifiNetwork network, string password)
        {
            try
            {
                using (var complete = new ManualResetEvent(false))
                using (var session = new Session())
                {
                    var adapterId = network.InterfaceId;
                    var parameters = new ConnectionParameters { BssType = network.BssType };
                    string profileName = network.Profile;
                    if (!String.IsNullOrEmpty(profileName))
                    {
                        parameters.Mode = ProfileMode;
                        parameters.Profile = profileName;
                    }
                    else if (network.Security)
                    {
                        parameters.Mode = TemporaryProfileMode;
                        profileName = "AeroDock-" + Guid.NewGuid().ToString("N");
                        parameters.Profile = CreateProfile(network, password, profileName);
                    }
                    else parameters.Mode = OpenDiscoveryMode;

                    uint mode = parameters.Mode;
                    uint reason = 0;
                    session.Register(delegate(ref Notification data, IntPtr context) {
                        if (data.Source != AcmSource || data.Code != ConnectionComplete || data.InterfaceId != adapterId ||
                            data.Data == IntPtr.Zero || data.DataSize < Marshal.SizeOf(typeof(ConnectionNotification))) return;
                        var connection = (ConnectionNotification)Marshal.PtrToStructure(data.Data, typeof(ConnectionNotification));
                        if (connection.Mode != mode || connection.BssType != network.BssType ||
                            (connection.Ssid.Length != 0 && !network.Ssid.SequenceEqual(SsidBytes(connection.Ssid))) ||
                            (!String.IsNullOrEmpty(profileName) && !String.Equals(connection.Profile, profileName, StringComparison.Ordinal)) ||
                            (connection.Ssid.Length == 0 && String.IsNullOrEmpty(profileName))) return;
                        reason = connection.Reason;
                        complete.Set();
                    });

                    if (network.Ssid.Length > 0)
                    {
                        var ssid = new Dot11Ssid { Length = (uint)network.Ssid.Length, Value = new byte[32] };
                        network.Ssid.CopyTo(ssid.Value, 0);
                        parameters.Ssid = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Dot11Ssid)));
                        Marshal.StructureToPtr(ssid, parameters.Ssid, false);
                    }
                    try { Check(WlanConnect(session.Handle, ref adapterId, ref parameters, IntPtr.Zero)); }
                    finally
                    {
                        parameters.Profile = null;
                        if (parameters.Ssid != IntPtr.Zero) Marshal.FreeHGlobal(parameters.Ssid);
                    }
                    if (!complete.WaitOne(TimeSpan.FromSeconds(20)))
                        return "Windows ещё не подтвердил подключение";
                    return reason == 0 ? null : "Не удалось подключиться к сети Wi-Fi";
                }
            }
            catch (Win32Exception ex) { return DiscoveryError(unchecked((uint)ex.NativeErrorCode), connecting: true); }
            catch (DllNotFoundException) { return "Wi-Fi недоступен в этой системе"; }
        }

        internal static bool IsPasswordValid(WifiNetwork network, string password)
        {
            return !String.IsNullOrEmpty(password) &&
                ((password.Length >= 8 && password.Length <= 63 && password.All(c => c >= ' ' && c <= '~')) ||
                (network.Authentication != 9 && password.Length == 64 && password.All(Uri.IsHexDigit)));
        }

        internal static string CreateProfile(WifiNetwork network, string password, string profileName = "AeroDock")
        {
            XNamespace ns = "http://www.microsoft.com/networking/WLAN/profile/v1";
            var security = new XElement(ns + "security",
                new XElement(ns + "authEncryption",
                    new XElement(ns + "authentication", network.Authentication == 9 ? "WPA3SAE" :
                        network.Authentication == 7 ? "WPA2PSK" : "WPAPSK"),
                    new XElement(ns + "encryption", network.Cipher == 2 ? "TKIP" : "AES"),
                    new XElement(ns + "useOneX", "false")),
                new XElement(ns + "sharedKey",
                    new XElement(ns + "keyType", password.Length == 64 ? "networkKey" : "passPhrase"),
                    new XElement(ns + "protected", "false"),
                    new XElement(ns + "keyMaterial", password)));
            var profile = new XElement(ns + "WLANProfile",
                new XElement(ns + "name", profileName),
                new XElement(ns + "SSIDConfig", new XElement(ns + "SSID",
                    new XElement(ns + "hex", BitConverter.ToString(network.Ssid).Replace("-", "")))),
                new XElement(ns + "connectionType", "ESS"),
                new XElement(ns + "connectionMode", "manual"),
                new XElement(ns + "MSM", security));
            return profile.ToString(SaveOptions.DisableFormatting);
        }

        private static string DiscoveryError(uint code, bool connecting = false)
        {
            switch (code)
            {
                case AccessDenied: return "Windows ограничил доступ к Wi-Fi. Проверьте разрешение на геолокацию.";
                case ServiceNotActive: return "Служба автонастройки WLAN выключена";
                case PowerStateInvalid: return "Wi-Fi выключен";
                default: return connecting ? "Не удалось подключиться к сети Wi-Fi" : "Не удалось получить список сетей Wi-Fi";
            }
        }

        private static void Scan(Session session, IList<InterfaceInfo> interfaces)
        {
            var pending = new HashSet<Guid>(interfaces.Select(adapter => adapter.Id));
            NotificationCallback callback = delegate(ref Notification data, IntPtr context)
            {
                if (data.Source != AcmSource || (data.Code != ScanComplete && data.Code != ScanFailed)) return;
                lock (pending)
                    if (pending.Remove(data.InterfaceId) && pending.Count == 0) Monitor.Pulse(pending);
            };
            if (!session.TryRegister(callback)) return;
            foreach (var adapter in interfaces)
            {
                var id = adapter.Id;
                if (WlanScan(session.Handle, ref id, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != 0)
                {
                    lock (pending) pending.Remove(id);
                }
            }
            lock (pending)
                if (pending.Count > 0) Monitor.Wait(pending, TimeSpan.FromSeconds(4));
        }

        private static List<InterfaceInfo> ReadInterfaces(IntPtr handle)
        {
            IntPtr list;
            Check(WlanEnumInterfaces(handle, IntPtr.Zero, out list));
            try
            {
                var adapters = new List<InterfaceInfo>();
                int count = Marshal.ReadInt32(list);
                int size = Marshal.SizeOf(typeof(InterfaceInfo));
                for (int i = 0; i < count; i++)
                    adapters.Add((InterfaceInfo)Marshal.PtrToStructure(IntPtr.Add(list, 8 + size * i), typeof(InterfaceInfo)));
                return adapters;
            }
            finally { WlanFreeMemory(list); }
        }

        private static uint ReadNetworks(IntPtr handle, InterfaceInfo adapter, List<WifiNetwork> networks)
        {
            IntPtr list;
            uint result = WlanGetAvailableNetworkList(handle, ref adapter.Id, 0, IntPtr.Zero, out list);
            if (result != 0) return result;
            try
            {
                int count = Marshal.ReadInt32(list);
                int size = Marshal.SizeOf(typeof(AvailableNetwork));
                for (int i = 0; i < count; i++)
                {
                    var native = (AvailableNetwork)Marshal.PtrToStructure(IntPtr.Add(list, 8 + size * i), typeof(AvailableNetwork));
                    var ssid = SsidBytes(native.Ssid);
                    string profile = (native.Flags & ProfileFlag) != 0 ? native.Profile : null;
                    if (ssid.Length == 0 && String.IsNullOrEmpty(profile)) continue;
                    var name = ssid.Length > 0 ? Encoding.UTF8.GetString(ssid) : profile;
                    name = new string(name.Select(c => Char.IsControl(c) ? '\uFFFD' : c).ToArray());
                    networks.Add(new WifiNetwork {
                        InterfaceId = adapter.Id, Adapter = adapter.Description, Name = name, Ssid = ssid, Profile = profile,
                        Connected = (native.Flags & ConnectedFlag) != 0, Connectable = native.Connectable != 0,
                        Signal = Math.Min(100u, native.Signal), Security = native.Security != 0,
                        Cipher = native.Cipher, Authentication = native.Authentication, BssType = native.BssType
                    });
                }
                return 0;
            }
            finally { WlanFreeMemory(list); }
        }

        private static byte[] SsidBytes(Dot11Ssid ssid)
        {
            return ssid.Value.Take((int)Math.Min(ssid.Length, 32u)).ToArray();
        }

        private static void Check(uint result)
        {
            if (result != 0) throw new Win32Exception(unchecked((int)result));
        }

        private sealed class Session : IDisposable
        {
            internal readonly IntPtr Handle;
            private NotificationCallback callback;

            internal Session()
            {
                uint version;
                Check(WlanOpenHandle(2, IntPtr.Zero, out version, out Handle));
            }

            internal void Register(NotificationCallback handler)
            {
                Check(SetCallback(AcmSource, handler));
            }

            internal bool TryRegister(NotificationCallback handler)
            {
                return SetCallback(AcmSource, handler) == 0;
            }

            private uint SetCallback(uint source, NotificationCallback handler)
            {
                uint previous;
                uint result = WlanRegisterNotification(Handle, source, 0, handler, IntPtr.Zero, IntPtr.Zero, out previous);
                if (result == 0) callback = handler;
                return result;
            }

            public void Dispose()
            {
                WlanCloseHandle(Handle, IntPtr.Zero);
                GC.KeepAlive(callback);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct InterfaceInfo
        {
            internal Guid Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] internal string Description;
            internal uint State;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Dot11Ssid
        {
            internal uint Length;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] internal byte[] Value;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct AvailableNetwork
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] internal string Profile;
            internal Dot11Ssid Ssid;
            internal uint BssType, BssidCount, Connectable, NotConnectableReason, PhyCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] internal uint[] PhyTypes;
            internal uint MorePhyTypes, Signal, Security, Authentication, Cipher, Flags, Reserved;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ConnectionParameters
        {
            internal uint Mode;
            internal string Profile;
            internal IntPtr Ssid, BssidList;
            internal uint BssType, Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Notification
        {
            internal uint Source, Code;
            internal Guid InterfaceId;
            internal uint DataSize;
            internal IntPtr Data;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ConnectionNotification
        {
            internal uint Mode;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] internal string Profile;
            internal Dot11Ssid Ssid;
            internal uint BssType, Security, Reason, Flags;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void NotificationCallback(ref Notification data, IntPtr context);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanOpenHandle(uint version, IntPtr reserved, out uint negotiatedVersion, out IntPtr handle);
        [DllImport("wlanapi.dll")]
        private static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);
        [DllImport("wlanapi.dll")]
        private static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll")]
        private static extern uint WlanGetAvailableNetworkList(IntPtr handle, ref Guid interfaceId, uint flags, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll")]
        private static extern uint WlanScan(IntPtr handle, ref Guid interfaceId, IntPtr ssid, IntPtr information, IntPtr reserved);
        [DllImport("wlanapi.dll")]
        private static extern uint WlanConnect(IntPtr handle, ref Guid interfaceId, ref ConnectionParameters parameters, IntPtr reserved);
        [DllImport("wlanapi.dll")]
        private static extern uint WlanRegisterNotification(IntPtr handle, uint source, int ignoreDuplicate, NotificationCallback callback,
            IntPtr context, IntPtr reserved, out uint previousSource);
        [DllImport("wlanapi.dll")]
        private static extern void WlanFreeMemory(IntPtr memory);
    }
}
