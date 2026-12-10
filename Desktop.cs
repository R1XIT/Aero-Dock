using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AeroDock
{
    internal sealed class RunningWindow
    {
        internal IntPtr Handle;
        internal string Title;
    }

    internal static class Desktop
    {
        private delegate bool WindowVisitor(IntPtr hwnd, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowVisitor visitor, IntPtr data);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] private static extern IntPtr GetClassLongPtr64(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "GetClassLongW")] private static extern uint GetClassLong32(IntPtr hwnd, int index);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out TrayBounds value, int size);
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();

        internal static List<RunningWindow> Windows(IntPtr dock, IntPtr menu)
        {
            var list = new List<RunningWindow>();
            var buffer = new StringBuilder(1024);
            EnumWindows(delegate(IntPtr hwnd, IntPtr data) {
                if (hwnd == dock || hwnd == menu || !IsWindowVisible(hwnd)) return true;
                const int appWindow = 0x40000, toolWindow = 0x80, noActivate = 0x08000000;
                int style = GetWindowLong(hwnd, -20);
                if ((style & appWindow) == 0 &&
                    ((style & (toolWindow | noActivate)) != 0 || GetWindow(hwnd, 4) != IntPtr.Zero)) return true;
                int cloaked;
                if (DwmGetWindowAttribute(hwnd, 14, out cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
                GetClassName(hwnd, buffer, buffer.Capacity);
                string name = buffer.ToString();
                if (name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd") return true;
                if (GetWindowText(hwnd, buffer, buffer.Capacity) != 0)
                    list.Add(new RunningWindow { Handle = hwnd, Title = buffer.ToString() });
                return true;
            }, IntPtr.Zero);
            return list;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ShellFileInfo
        {
            internal IntPtr Icon;
            internal int Index;
            internal uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] internal string TypeName;
        }

        [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetFileIcon(string path, uint attributes, out ShellFileInfo info, uint size, uint flags);
        [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW")]
        private static extern IntPtr GetShellItemIcon(IntPtr item, uint attributes, out ShellFileInfo info, uint size, uint flags);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr item, uint mask, out uint attributes);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);

        internal static ImageSource Icon(IntPtr hwnd, string executable)
        {
            IntPtr icon;
            var dpi = new IntPtr((int)GetDpiForWindow(hwnd));
            SendMessageTimeout(hwnd, 0x7f, new IntPtr(1), dpi, 2, 60, out icon);
            if (icon == IntPtr.Zero)
                icon = IntPtr.Size == 8 ? GetClassLongPtr64(hwnd, -14) : new IntPtr(unchecked((int)GetClassLong32(hwnd, -14)));
            BitmapSource large = ReadIcon(icon);
            if (large != null && large.PixelWidth >= 32) return large;
            ImageSource file = executable == null ? null : Icon(executable);
            if (file != null) return file;
            if (large != null) return large;
            SendMessageTimeout(hwnd, 0x7f, new IntPtr(2), dpi, 2, 60, out icon);
            return ReadIcon(icon);
        }

        internal static ImageSource Icon(string target)
        {
            target = Environment.ExpandEnvironmentVariables(target);
            const uint getIcon = 0x100, useItemId = 0x8;
            uint size = (uint)Marshal.SizeOf(typeof(ShellFileInfo));
            ShellFileInfo info;
            if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                IntPtr item;
                uint attributes;
                if (SHParseDisplayName(target, IntPtr.Zero, out item, 0, out attributes) != 0 || item == IntPtr.Zero) return null;
                try { if (GetShellItemIcon(item, 0, out info, size, getIcon | useItemId) == IntPtr.Zero) return null; }
                finally { Marshal.FreeCoTaskMem(item); }
            }
            else
            {
                if (!System.IO.Path.IsPathRooted(target))
                    target = System.IO.Path.Combine(Environment.SystemDirectory, target);
                if (!System.IO.File.Exists(target) || GetFileIcon(target, 0, out info, size, getIcon) == IntPtr.Zero) return null;
            }
            try { return ReadIcon(info.Icon); }
            finally { if (info.Icon != IntPtr.Zero) DestroyIcon(info.Icon); }
        }

        private static BitmapSource ReadIcon(IntPtr icon)
        {
            if (icon == IntPtr.Zero) return null;
            try
            {
                var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            catch (ArgumentException) { return null; }
            catch (ExternalException) { return null; }
        }

        internal static bool SwitchTo(IntPtr hwnd, bool minimize)
        {
            if (!IsWindow(hwnd)) return false;
            if (IsIconic(hwnd)) ShowWindowAsync(hwnd, 9);
            else if (minimize) { ShowWindowAsync(hwnd, 6); return false; }
            return SetForegroundWindow(hwnd);
        }

        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr processId);
        [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] internal static extern bool LockWorkStation();
        [DllImport("powrprof.dll")] [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate,
            [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool disableWakeEvents);

        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

        internal static string WindowExecutable(IntPtr hwnd)
        {
            uint processId;
            GetWindowThreadProcessId(hwnd, out processId);
            if (processId == 0) return null;
            try
            {
                using (var process = System.Diagnostics.Process.GetProcessById((int)processId))
                {
                    string path = process.MainModule.FileName;
                    return path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) ? null : path;
                }
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return null; }
        }

        internal static string RestartDock(string configuredExecutable)
        {
            IntPtr dockWindow = IntPtr.Zero;
            string runningExecutable = null;
            var title = new StringBuilder(32);
            EnumWindows(delegate(IntPtr hwnd, IntPtr data) {
                if (GetWindowText(hwnd, title, title.Capacity) == 0 || title.ToString() != "Aero Dock")
                    return true;
                string candidate = WindowExecutable(hwnd);
                if (!DockInstallation.BuildTimestamp(candidate).HasValue) return true;
                runningExecutable = candidate;
                dockWindow = hwnd;
                return false;
            }, IntPtr.Zero);
            string executable = DockInstallation.FindNewest(configuredExecutable, runningExecutable,
                DockAutostart.RegisteredExecutable(), DockInstallation.ReadRemembered());
            if (executable == null)
                throw new System.IO.FileNotFoundException("Не найдена установленная сборка Aero Dock.");

            uint processId;
            if (dockWindow != IntPtr.Zero && GetWindowThreadProcessId(dockWindow, out processId) != 0)
            {
                using (var previous = Process.GetProcessById((int)processId))
                {
                    const uint close = 0x0010;
                    if (!PostMessage(dockWindow, close, IntPtr.Zero, IntPtr.Zero) && !previous.HasExited)
                        throw new InvalidOperationException("Не удалось закрыть Aero Dock.");
                    if (!previous.WaitForExit(5000))
                        throw new InvalidOperationException("Aero Dock не завершился за 5 секунд.");
                }
            }

            using (var next = Process.Start(new ProcessStartInfo(executable, "--after-restart") { UseShellExecute = false }))
            {
                if (next == null || next.WaitForExit(3500))
                    throw new InvalidOperationException("Не удалось запустить Aero Dock.");
            }
            return executable;
        }

        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(IntPtr handle, ref uint length, StringBuilder id);

        internal static string WindowPackageKey(IntPtr window)
        {
            IntPtr child = FindWindowEx(window, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
            uint pid;
            GetWindowThreadProcessId(child == IntPtr.Zero ? window : child, out pid);
            IntPtr process = OpenProcess(0x1000, false, pid);
            if (process == IntPtr.Zero) return null;
            try
            {
                var id = new StringBuilder(160);
                uint length = (uint)id.Capacity;
                return GetApplicationUserModelId(process, ref length, id) == 0 ? @"shell:AppsFolder\" + id : null;
            }
            finally { CloseHandle(process); }
        }

        internal static List<string> StartMenuShortcuts()
        {
            var shortcuts = new List<string>();
            foreach (var folder in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu })
            {
                string programs = System.IO.Path.Combine(Environment.GetFolderPath(folder), "Programs");
                if (!System.IO.Directory.Exists(programs)) continue;
                try
                {
                    foreach (string path in System.IO.Directory.EnumerateFiles(programs, "*.lnk", System.IO.SearchOption.AllDirectories))
                        shortcuts.Add(path);
                }
                catch (UnauthorizedAccessException) { }
                catch (System.IO.IOException) { }
            }
            return shortcuts;
        }

        internal static string ApplicationKey(string target)
        {
            if (string.IsNullOrEmpty(target)) return null;
            string path = Environment.ExpandEnvironmentVariables(target);
            if (path.Equals("ms-settings:", StringComparison.OrdinalIgnoreCase))
                return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "ImmersiveControlPanel", "SystemSettings.exe");

            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                object shell = null, shortcut = null;
                try
                {
                    var shellType = Type.GetTypeFromProgID("WScript.Shell");
                    if (shellType == null) return path;
                    shell = Activator.CreateInstance(shellType);
                    shortcut = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { path });
                    var targetPath = (string)shortcut.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, shortcut, null);
                    if (string.IsNullOrWhiteSpace(targetPath)) return path;
                    path = Environment.ExpandEnvironmentVariables(targetPath);
                }
                catch (ExternalException) { return path; }
                catch (System.Reflection.TargetInvocationException) { return path; }
                catch (MissingMemberException) { return path; }
                finally
                {
                    if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.ReleaseComObject(shortcut);
                    if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
                }
            }

            try
            {
                if (System.IO.Path.IsPathRooted(path)) return System.IO.Path.GetFullPath(path);
                if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    var resolved = new StringBuilder(1024);
                    uint length = SearchPath(null, path, null, (uint)resolved.Capacity, resolved, IntPtr.Zero);
                    if (length > 0 && length < resolved.Capacity) return resolved.ToString();
                }
            }
            catch (ArgumentException) { }
            return path;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint SearchPath(string search, string file, string extension, uint capacity, StringBuilder result, IntPtr part);

        internal static string InputLanguage()
        {
            uint thread = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
            int language = unchecked((int)GetKeyboardLayout(thread).ToInt64()) & 0xffff;
            try { return System.Globalization.CultureInfo.GetCultureInfo(language).TwoLetterISOLanguageName.ToUpperInvariant(); }
            catch (System.Globalization.CultureNotFoundException) { return ""; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TrayBounds { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out TrayBounds bounds);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

        internal static bool AnchorTrayOverflow(Point anchor)
        {
            IntPtr popup = FindWindow("NotifyIconOverflowWindow", null);
            TrayBounds rect;
            if (!IsWindowVisible(popup) || !GetWindowRect(popup, out rect)) return false;
            int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
            int left = Math.Max(0, Math.Min(GetSystemMetrics(0) - width, (int)anchor.X - width / 2));
            int top = Math.Max(0, (int)anchor.Y - height);
            const uint noSizeNoZOrderNoActivate = 0x15;
            return SetWindowPos(popup, IntPtr.Zero, left, top, 0, 0, noSizeNoZOrderNoActivate);
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct CursorPoint { internal int X, Y; }
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out CursorPoint point);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(CursorPoint point, uint flags);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

        internal static bool NeedsOverlay(IntPtr dock)
        {
            uint ownProcess;
            GetWindowThreadProcessId(dock, out ownProcess);
            IntPtr primary = MonitorFromPoint(new CursorPoint(), 1);
            var className = new StringBuilder(128);
            int width = GetSystemMetrics(0), height = GetSystemMetrics(1);
            IntPtr shell = GetShellWindow();
            // Maximized and fullscreen windows need the screen edge even when a smaller window has focus.
            return !EnumWindows(delegate(IntPtr window, IntPtr data) {
                if (window == dock || window == shell ||
                    !IsWindowVisible(window) || IsIconic(window)) return true;
                bool maximized = IsZoomed(window);
                TrayBounds rect;
                if (!GetWindowRect(window, out rect) || (!maximized && !CoversScreen(rect, width, height)))
                    return true;

                if (MonitorFromWindow(window, 2) != primary || IsDockOrShellWindow(window, ownProcess, className))
                    return true;
                int cloaked;
                if (DwmGetWindowAttribute(window, 14, out cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
                if (maximized) return false;
                TrayBounds frame;
                if (DwmGetWindowAttribute(window, 9, out frame, Marshal.SizeOf(typeof(TrayBounds))) == 0)
                    rect = frame;
                return !CoversScreen(rect, width, height);
            }, IntPtr.Zero);
        }

        private static bool IsDockOrShellWindow(IntPtr window, uint ownProcess, StringBuilder className)
        {
            uint process;
            GetWindowThreadProcessId(window, out process);
            if (process == ownProcess) return true;
            className.Length = 0;
            GetClassName(window, className, className.Capacity);
            string name = className.ToString();
            return name == "NotifyIconOverflowWindow" || name == "Shell_TrayWnd" ||
                name == "Shell_SecondaryTrayWnd" || name == "Progman" || name == "WorkerW";
        }

        private static bool CoversScreen(TrayBounds rect, int width, int height)
        {
            return rect.Left <= 0 && rect.Top <= 0 && rect.Right >= width && rect.Bottom >= height - 1;
        }

        internal static bool PointerOverDock(IntPtr dock, bool hidden)
        {
            CursorPoint cursor;
            TrayBounds rect;
            if (!GetCursorPos(out cursor) || !GetWindowRect(dock, out rect)) return false;
            int edge = GetSystemMetrics(1);
            return cursor.X >= rect.Left && cursor.X < rect.Right &&
                cursor.Y >= (hidden ? edge - 3 : rect.Top) && cursor.Y < edge;
        }

        internal static bool MouseButtonDown
        {
            get { return (GetAsyncKeyState(1) & 0x8000) != 0 || (GetAsyncKeyState(2) & 0x8000) != 0; }
        }

        internal static bool TryReadWindowCenter(IntPtr window, out Point position)
        {
            TrayBounds rect;
            if (IsIconic(window) || !GetWindowRect(window, out rect) || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
            {
                position = new Point();
                return false;
            }
            position = new Point((rect.Left + rect.Right) / 2.0, (rect.Top + rect.Bottom) / 2.0);
            return true;
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr hwnd, int index, int flags);

        internal static void MakeAnimationClickThrough(IntPtr window)
        {
            const int extendedStyle = -20, transparent = 0x20, noActivate = 0x08000000;
            SetWindowLong(window, extendedStyle, GetWindowLong(window, extendedStyle) | transparent | noActivate);
        }

        internal static bool WindowExists(IntPtr handle) { return IsWindow(handle); }

        internal static bool TrayOverflowVisible
        {
            get { return IsWindowVisible(FindWindow("NotifyIconOverflowWindow", null)); }
        }

        internal static void OpenTrayOverflow()
        {
            IntPtr area = FindWindowEx(SystemTaskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (area == IntPtr.Zero) return;
            IntPtr chevron = FindWindowEx(area, IntPtr.Zero, "Button", null);
            if (chevron != IntPtr.Zero)
                PostMessage(chevron, 0x00f5, IntPtr.Zero, IntPtr.Zero);
        }

        internal static void CloseTrayOverflow()
        {
            IntPtr window = FindWindow("NotifyIconOverflowWindow", null);
            if (IsWindowVisible(window))
            {
                IntPtr area = FindWindowEx(SystemTaskbar, IntPtr.Zero, "TrayNotifyWnd", null);
                IntPtr chevron = area == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(area, IntPtr.Zero, "Button", null);
                if (chevron != IntPtr.Zero)
                    PostMessage(chevron, 0x00f5, IntPtr.Zero, IntPtr.Zero);
            }
        }

        internal static IntPtr SystemTaskbar { get { return FindWindow("Shell_TrayWnd", null); } }

        internal static void ShowSystemTaskbar(bool show)
        {
            IntPtr hwnd = SystemTaskbar;
            if (hwnd != IntPtr.Zero && IsWindowVisible(hwnd) != show) ShowWindowAsync(hwnd, show ? 4 : 0);
        }
    }

    internal sealed class AppBar : IDisposable
    {
        private const uint New = 0, Remove = 1, QueryPos = 2, SetPos = 3, GetState = 4, SetState = 10;
        private const int PositionChanged = 1;
        [StructLayout(LayoutKind.Sequential)]
        private struct Bounds { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Data
        {
            internal int Size;
            internal IntPtr Window;
            internal uint Callback, Edge;
            internal Bounds Rect;
            internal IntPtr Parameter;
        }
        [DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(uint message, ref Data data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
        private readonly HwndSource source;
        private readonly Window window;
        private readonly uint callback = RegisterWindowMessage("AeroDock.AppBar");
        private readonly uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        private readonly int originalState;
        private Bounds? reservation;
        private Bounds? reservationRequest;
        private Point? screenAnchor;
        [StructLayout(LayoutKind.Sequential)]
        private struct WindowPosition
        {
            internal IntPtr Window, InsertAfter;
            internal int X, Y, Width, Height;
            internal uint Flags;
        }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Bounds bounds);
        private bool updating;
        private bool disposed;

        internal AppBar(Window window)
        {
            this.window = window;
            source = (HwndSource)PresentationSource.FromVisual(window);
            var data = ForWindow(source.Handle);
            data.Callback = callback;
            var shell = ForWindow(Desktop.SystemTaskbar);
            originalState = (int)SHAppBarMessage(GetState, ref shell).ToUInt32();
            if (SHAppBarMessage(New, ref data) == UIntPtr.Zero)
                throw new InvalidOperationException("Windows не удалось зарегистрировать панель Aero Dock.");

            try
            {
                var watcher = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName,
                    "--restore-taskbar " + System.Diagnostics.Process.GetCurrentProcess().Id + " " + originalState)
                    { UseShellExecute = false, CreateNoWindow = true });
                if (watcher == null) throw new InvalidOperationException("Не удалось запустить восстановление панели Windows.");
                watcher.Dispose();
                source.AddHook(Receive);
                ReplaceSystemTaskbar();
            }
            catch
            {
                SHAppBarMessage(Remove, ref data);
                RestoreSystemTaskbar(originalState);
                throw;
            }
        }

        private static Data ForWindow(IntPtr hwnd)
        {
            return new Data { Size = Marshal.SizeOf(typeof(Data)), Window = hwnd };
        }

        private void ReplaceSystemTaskbar()
        {
            var data = ForWindow(Desktop.SystemTaskbar);
            data.Parameter = new IntPtr(originalState | 1);
            SHAppBarMessage(SetState, ref data);
            Desktop.ShowSystemTaskbar(false);
        }

        internal static void RestoreSystemTaskbar(int state)
        {
            var data = ForWindow(Desktop.SystemTaskbar);
            data.Parameter = new IntPtr(state);
            SHAppBarMessage(SetState, ref data);
            Desktop.ShowSystemTaskbar(true);
        }

        internal void Layout(int gap, bool overlay, double reservedHeight)
        {
            if (disposed || updating || window.ActualHeight <= 0) return;
            updating = true;
            try
            {

                Desktop.ShowSystemTaskbar(false);
                var dpi = source.CompositionTarget.TransformToDevice;
                int height = (int)Math.Ceiling(window.ActualHeight * dpi.M22);
                int occupiedHeight = (int)Math.Ceiling(Math.Min(window.ActualHeight, reservedHeight) * dpi.M22);
                int width = (int)Math.Ceiling(window.ActualWidth * dpi.M11);
                int padding = (int)Math.Ceiling(gap * dpi.M22);
                var data = ForWindow(source.Handle);
                data.Edge = 3;
                int screenWidth = GetSystemMetrics(0);
                int screenBottom = GetSystemMetrics(1);
                int x = (screenWidth - width) / 2;
                int y = screenBottom - height - padding;
                screenAnchor = new Point(x, y);
                var request = new Bounds { Right = screenWidth, Bottom = screenBottom, Top = overlay ? 0 : occupiedHeight + padding };
                if (!reservationRequest.HasValue || !reservationRequest.Value.Equals(request))
                {
                    data.Rect.Right = screenWidth;
                    data.Rect.Bottom = screenBottom;
                    SHAppBarMessage(QueryPos, ref data);
                    data.Rect.Top = data.Rect.Bottom - request.Top;
                    if (!reservation.HasValue || !reservation.Value.Equals(data.Rect))
                    {
                        reservation = data.Rect;
                        SHAppBarMessage(SetPos, ref data);
                    }
                    reservationRequest = request;
                }

                // Explorer's appbar rectangle controls workspace reservation only.
                // Keep the floating window on the physical screen edge in both modes.
                Bounds current;
                const uint noSizeNoZOrderNoActivate = 0x15;
                if (!GetWindowRect(source.Handle, out current) || current.Left != x || current.Top != y)
                    SetWindowPos(source.Handle, IntPtr.Zero, x, y, 0, 0, noSizeNoZOrderNoActivate);
            }
            finally { updating = false; }
        }

        private IntPtr Receive(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int windowPositionChanging = 0x0046;
            if (message == windowPositionChanging && screenAnchor.HasValue && !disposed)
            {
                var position = (WindowPosition)Marshal.PtrToStructure(lParam, typeof(WindowPosition));
                const uint noMove = 0x0002;
                if ((position.Flags & noMove) == 0)
                {
                    position.X = (int)screenAnchor.Value.X;
                    position.Y = (int)screenAnchor.Value.Y;
                    Marshal.StructureToPtr(position, lParam, false);
                }
            }
            else if (message == taskbarCreated)
            {
                reservation = null;
                reservationRequest = null;
                var data = ForWindow(hwnd);
                data.Callback = callback;
                SHAppBarMessage(New, ref data);
                ReplaceSystemTaskbar();
            }
            else if (message == callback && wParam.ToInt32() == PositionChanged && !updating)
                reservationRequest = null;
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            var data = ForWindow(source.Handle);
            SHAppBarMessage(Remove, ref data);
            RestoreSystemTaskbar(originalState);
        }
    }

    internal sealed class StartKey : IDisposable
    {
        private const int LeftWin = 0x5b, RightWin = 0x5c;
        private const ushort MenuMaskKey = 0xe8;
        private static readonly IntPtr ReplayMarker = new IntPtr(0x41444f43);
        private readonly System.Windows.Threading.Dispatcher dispatcher;
        private readonly Action toggle;
        private readonly Callback callback;
        private readonly IntPtr hook;
        private int candidate;
        private KeyEvent pending;

        private delegate IntPtr Callback(int code, IntPtr message, IntPtr data);
        [StructLayout(LayoutKind.Sequential)]
        private struct KeyEvent
        {
            internal int Key, Scan, Flags, Time;
            internal IntPtr Extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            internal ushort Key, Scan;
            internal uint Flags, Time;
            internal IntPtr Extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            internal int X, Y;
            internal uint Data, Flags, Time;
            internal IntPtr Extra;
        }
        [StructLayout(LayoutKind.Explicit)]
        private struct InputPayload
        {
            [FieldOffset(0)] internal KeyboardInput Keyboard;
            [FieldOffset(0)] internal MouseInput Mouse;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            internal uint Type;
            internal InputPayload Payload;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int type, Callback callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr handle);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int inputSize);

        internal StartKey(System.Windows.Threading.Dispatcher dispatcher, Action toggle)
        {
            this.dispatcher = dispatcher;
            this.toggle = toggle;
            callback = Handle;
            hook = SetWindowsHookEx(13, callback, GetModuleHandle(null), 0);
        }

        internal bool IsInstalled { get { return hook != IntPtr.Zero; } }

        private IntPtr Handle(int code, IntPtr message, IntPtr data)
        {
            if (code != 0) return CallNextHookEx(hook, code, message, data);
            var key = (KeyEvent)Marshal.PtrToStructure(data, typeof(KeyEvent));
            if (key.Extra == ReplayMarker) return CallNextHookEx(hook, code, message, data);
            bool released = (key.Flags & 0x80) != 0;
            bool win = key.Key == LeftWin || key.Key == RightWin;

            if (candidate == 0 && win && !released && !Down(0x10) && !Down(0x11) && !Down(0x12) &&
                !Down(key.Key == LeftWin ? RightWin : LeftWin))
            {
                candidate = key.Key;
                pending = key;
                return new IntPtr(1);
            }

            if (candidate != 0 && key.Key == candidate)
            {
                if (released)
                {
                    candidate = 0;
                    dispatcher.BeginInvoke(toggle);
                }
                return new IntPtr(1);
            }

            if (candidate != 0 && !released)
            {
                candidate = 0;
                // Replay the deferred Win down together with the first key of the shortcut.
                var sequence = new[] { Keyboard(pending), Keyboard(key) };
                if (SendInput((uint)sequence.Length, sequence, Marshal.SizeOf(typeof(Input))) == sequence.Length)
                    return new IntPtr(1);
            }

            return CallNextHookEx(hook, code, message, data);
        }

        private static bool Down(int key) { return (GetAsyncKeyState(key) & 0x8000) != 0; }

        private static Input Keyboard(KeyEvent key)
        {
            return new Input {
                Type = 1,
                Payload = new InputPayload { Keyboard = new KeyboardInput {
                    Key = (ushort)key.Key, Scan = (ushort)key.Scan, Flags = (uint)(key.Flags & 1), Extra = ReplayMarker
                } }
            };
        }

        public void Dispose()
        {
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        }
    }
}
