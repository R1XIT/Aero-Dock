using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace AeroDock
{
    internal sealed class CodexQuota
    {
        internal readonly string Window;
        internal readonly double Remaining;
        internal readonly DateTimeOffset? ResetAt;

        internal CodexQuota(string window, double remaining, DateTimeOffset? resetAt)
        {
            Window = window;
            Remaining = remaining;
            ResetAt = resetAt;
        }
    }

    internal sealed class CodexQuotaSnapshot
    {
        internal readonly CodexQuota Primary, Secondary;
        internal readonly string Status;

        internal CodexQuotaSnapshot(string status, CodexQuota primary = null, CodexQuota secondary = null)
        {
            Status = status;
            Primary = primary;
            Secondary = secondary;
        }
    }

    internal static class CodexLimits
    {
        internal static CodexQuotaSnapshot Read()
        {
            string executable;
            try { executable = FindExecutable(); }
            catch (IOException) { return new CodexQuotaSnapshot("Нет данных"); }
            catch (UnauthorizedAccessException) { return new CodexQuotaSnapshot("Нет данных"); }
            catch (ArgumentException) { return new CodexQuotaSnapshot("Нет данных"); }
            if (executable == null) return new CodexQuotaSnapshot("Codex не найден");
            var start = new ProcessStartInfo(executable, "app-server --listen stdio://") {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            try
            {
                using (var process = Process.Start(start))
                {
                    if (process == null) return new CodexQuotaSnapshot("Нет данных");
                    try
                    {
                        process.ErrorDataReceived += delegate { };
                        process.BeginErrorReadLine();
                        var deadline = Stopwatch.StartNew();
                        process.StandardInput.WriteLine("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"aerodock\",\"title\":\"Aero Dock\",\"version\":\"1.0\"}}}");
                        process.StandardInput.Flush();
                        if (Result(process, deadline, 1) == null) return new CodexQuotaSnapshot("Нет данных");
                        process.StandardInput.WriteLine("{\"method\":\"initialized\"}");
                        process.StandardInput.WriteLine("{\"id\":2,\"method\":\"account/rateLimits/read\"}");
                        process.StandardInput.Flush();
                        var response = Result(process, deadline, 2);
                        return response == null ? new CodexQuotaSnapshot("Нет данных") : Parse(response);
                    }
                    finally
                    {
                        try { process.StandardInput.Close(); } catch (IOException) { }
                        if (!process.WaitForExit(700)) process.Kill();
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("Codex limits unavailable ({0}).", ex.GetType().Name);
                return new CodexQuotaSnapshot("Нет данных");
            }
        }

        private static Dictionary<string, object> Result(Process process, Stopwatch deadline, int id)
        {
            var json = new JavaScriptSerializer();
            while (deadline.ElapsedMilliseconds < 12000)
            {
                var read = process.StandardOutput.ReadLineAsync();
                int remaining = Math.Max(0, 12000 - (int)deadline.ElapsedMilliseconds);
                if (!read.Wait(remaining) || read.Result == null) return null;
                var message = json.DeserializeObject(read.Result) as Dictionary<string, object>;
                if (object.Equals(Value(message, "id"), id))
                    return Value(message, "result") as Dictionary<string, object>;
            }
            return null;
        }

        internal static CodexQuotaSnapshot Parse(Dictionary<string, object> response)
        {
            var buckets = Value(response, "rateLimitsByLimitId") as Dictionary<string, object>;
            var limits = (Value(buckets, "codex") ?? Value(response, "rateLimits")) as Dictionary<string, object>;
            var primary = ParseWindow(Value(limits, "primary"));
            var secondary = ParseWindow(Value(limits, "secondary"));
            return new CodexQuotaSnapshot(primary == null && secondary == null ? "Нет данных" : null, primary, secondary);
        }

        private static CodexQuota ParseWindow(object raw)
        {
            var window = raw as Dictionary<string, object>;
            var consumed = Value(window, "usedPercent");
            var duration = Value(window, "windowDurationMins");
            if (consumed == null || duration == null) return null;
            double remaining = Math.Max(0, Math.Min(100, 100 - Convert.ToDouble(consumed, CultureInfo.InvariantCulture)));
            int minutes = Convert.ToInt32(duration, CultureInfo.InvariantCulture);
            if (minutes <= 0) return null;
            string label = minutes % 1440 == 0 ? minutes / 1440 + " д" : minutes % 60 == 0 ? minutes / 60 + " ч" : minutes + " мин";
            DateTimeOffset? resetAt = null;
            var reset = Value(window, "resetsAt");
            if (reset != null)
            {
                double timestamp = Convert.ToDouble(reset, CultureInfo.InvariantCulture);
                if (timestamp > 0 && timestamp < 253402300799)
                    resetAt = new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(timestamp);
            }
            return new CodexQuota(label, remaining, resetAt);
        }

        private static object Value(Dictionary<string, object> obj, string name)
        {
            object value;
            return obj != null && obj.TryGetValue(name, out value) ? value : null;
        }

        private static string FindExecutable()
        {
            foreach (string entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                string folder = entry.Trim().Trim('"');
                if (folder.Length == 0 || !Path.IsPathRooted(folder)) continue;
                string path = Path.Combine(folder, "codex.exe");
                if (File.Exists(path)) return path;
            }
            string bin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI", "Codex", "bin");
            if (!Directory.Exists(bin)) return null;
            return Directory.EnumerateFiles(bin, "codex.exe", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        }
    }
}
