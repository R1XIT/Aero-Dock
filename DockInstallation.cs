using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace AeroDock
{
    internal static class DockInstallation
    {
        private const string Executable = "AeroDock.exe";
        private static string LaunchRecord { get { return Path.Combine(Path.GetDirectoryName(Settings.Path), "dock-executable.txt"); } }

        internal static string FindNewest(string configured, string running, string registered, string remembered)
        {
            string newest = null;
            uint newestTimestamp = 0;
            var checkedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string executable in Candidates(configured, running, registered, remembered))
            {
                if (string.IsNullOrEmpty(executable) || !checkedPaths.Add(executable)) continue;
                uint? timestamp = BuildTimestamp(executable);
                if (timestamp.HasValue && (newest == null || timestamp.Value > newestTimestamp))
                {
                    newest = executable;
                    newestTimestamp = timestamp.Value;
                }
            }
            return newest;
        }

        private static IEnumerable<string> Candidates(string configured, string running, string registered, string remembered)
        {
            yield return configured;
            yield return running;
            yield return registered;
            yield return remembered;
            var configuredDirectory = new DirectoryInfo(Path.GetDirectoryName(configured));
            DirectoryInfo root = configuredDirectory.Name.Equals("bin", StringComparison.OrdinalIgnoreCase)
                ? configuredDirectory : configuredDirectory.Parent;
            if (root == null || !root.Name.Equals("bin", StringComparison.OrdinalIgnoreCase)) yield break;
            yield return Path.Combine(root.FullName, Executable);
            DirectoryInfo[] folders;
            try { folders = root.GetDirectories(); }
            catch (IOException) { yield break; }
            catch (UnauthorizedAccessException) { yield break; }
            foreach (DirectoryInfo folder in folders)
                yield return Path.Combine(folder.FullName, Executable);
        }

        internal static uint? BuildTimestamp(string executable)
        {
            try
            {
                if (string.IsNullOrEmpty(executable) || !Path.IsPathRooted(executable) ||
                    !string.Equals(Path.GetFileName(executable), Executable, StringComparison.OrdinalIgnoreCase) || !File.Exists(executable))
                    return null;
                if (AssemblyName.GetAssemblyName(executable).Name != "AeroDock") return null;
                // The Windows compiler puts the build time in the COFF header. Copying an EXE keeps it intact.
                using (var file = new FileStream(executable, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new BinaryReader(file))
                {
                    file.Position = 0x3c;
                    long header = reader.ReadUInt32();
                    if (header < 0x40 || header > file.Length - 12) return null;
                    file.Position = header;
                    if (reader.ReadUInt32() != 0x00004550) return null;
                    file.Position = header + 8;
                    return reader.ReadUInt32();
                }
            }
            catch (BadImageFormatException) { return null; }
            catch (ArgumentException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        internal static string ReadRemembered()
        {
            try { return File.Exists(LaunchRecord) ? File.ReadAllText(LaunchRecord).Trim() : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        internal static void Remember(string executable)
        {
            uint? current = BuildTimestamp(executable);
            uint? remembered = BuildTimestamp(ReadRemembered());
            if (!current.HasValue || (remembered.HasValue && remembered.Value >= current.Value)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LaunchRecord));
                File.WriteAllText(LaunchRecord, executable);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
