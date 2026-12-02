using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace NestOfNET.Engine
{
    internal static class AppInfo
    {
        public const string Product = "NestOfNET";
        public const string Version = "2.0.0";
        public const string EngineFile = "NestOfNET.Engine.exe";
        public const string GuiFile = "NestOfNET.exe";
        public const string Tagline = "Tek yuva, tüm bağlantılar";
        public const int ControlPort = 9098;
        public const int ClashPort = 9099;
        public const int FragPort = 1081;
        public const string TunName = "NestOfNET";
        public const string TaskHost = "NestOfNETHost";
        public const string TaskGuard = "NestOfNETGuard";
        public const string ServiceName = "NestOfNET";
        public const string FirewallPrefix = "NestOfNET";
    }

    internal static class Paths
    {
        private static string _overrideData;
        private static string _overrideUser;

        public static string AppDir
        {
            get
            {
                try
                {
                    string path = Process.GetCurrentProcess().MainModule.FileName;
                    return Path.GetDirectoryName(path);
                }
                catch
                {
                    return AppDomain.CurrentDomain.BaseDirectory;
                }
            }
        }

        public static bool IsPortable
        {
            get { return File.Exists(Path.Combine(AppDir, "portable.txt")); }
        }

        public static string DataDir
        {
            get
            {
                if (!string.IsNullOrEmpty(_overrideData)) return _overrideData;
                if (IsPortable) return Path.Combine(AppDir, "data");
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NestOfNET");
            }
        }

        public static string UserDir
        {
            get
            {
                if (!string.IsNullOrEmpty(_overrideUser)) return _overrideUser;
                if (IsPortable) return Path.Combine(AppDir, "data");
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NestOfNET");
            }
        }

        public static string EngineCacheDir { get { return Path.Combine(UserDir, "engine", AppInfo.Version); } }
        public static string UiSettingsPath { get { return Path.Combine(UserDir, "ui.json"); } }
        public static string CrashLogPath { get { return Path.Combine(UserDir, "crash.log"); } }
        public static string ProgressPath { get { return Path.Combine(UserDir, "progress.jsonl"); } }
        public static string DataProgressPath { get { return Path.Combine(DataDir, "progress.jsonl"); } }

        public static string AccountPath { get { return Path.Combine(DataDir, "account.json"); } }
        public static string ScopePath { get { return Path.Combine(DataDir, "scope.json"); } }
        public static string EngineSettingsPath { get { return Path.Combine(DataDir, "engine.json"); } }
        public static string StatePath { get { return Path.Combine(DataDir, "state.json"); } }
        public static string TokenPath { get { return Path.Combine(DataDir, "control.token"); } }
        public static string StatsPath { get { return Path.Combine(DataDir, "stats.json"); } }
        public static string LeakGuardPath { get { return Path.Combine(DataDir, "leak-guard.json"); } }
        public static string ProfilesPath { get { return Path.Combine(DataDir, "profiles.json"); } }
        public static string EndpointsPath { get { return Path.Combine(DataDir, "endpoints.json"); } }
        public static string PurgeResultPath { get { return Path.Combine(Path.GetTempPath(), "NestOfNET-purge.json"); } }
        public static string ConfigPath { get { return Path.Combine(DataDir, "config.json"); } }
        public static string ProbeDir { get { return Path.Combine(DataDir, "probe"); } }
        public static string HostLogPath { get { return Path.Combine(DataDir, "host.log"); } }
        public static string TunnelLogPath { get { return Path.Combine(DataDir, "tunnel.log"); } }
        public static string FragLogPath { get { return Path.Combine(DataDir, "frag.log"); } }
        public static string GuardLogPath { get { return Path.Combine(DataDir, "guard.log"); } }
        public static string EventsPath { get { return Path.Combine(DataDir, "events.jsonl"); } }
        public static string SingBoxPath { get { return Path.Combine(DataDir, "sing-box.exe"); } }
        public static string WintunPath { get { return Path.Combine(DataDir, "wintun.dll"); } }
        /// <summary>The Cable Engine host binary, deployed next to wintun.dll.</summary>
        public static string CableExePath { get { return Path.Combine(DataDir, "cable.exe"); } }
        public static string CableCachePath { get { return Path.Combine(EngineCacheDir, "cable.exe"); } }
        public static string WintunCachePath { get { return Path.Combine(EngineCacheDir, "wintun.dll"); } }
        public static string HostPidPath { get { return Path.Combine(DataDir, "host.pid"); } }
        public static string StatsLockPath { get { return Path.Combine(DataDir, "stats.lock"); } }

        public static void UseDataDir(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            _overrideData = Path.GetFullPath(path);
            _overrideUser = Path.GetFullPath(path);
        }

        public static void ResetOverrides()
        {
            _overrideData = null;
            _overrideUser = null;
        }

        public static void EnsureDirectories()
        {
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(UserDir);
            Directory.CreateDirectory(Path.GetDirectoryName(EngineCacheDir));
        }

        public static string Combine(string first, params string[] rest)
        {
            string result = first;
            foreach (string item in rest) result = Path.Combine(result, item);
            return result;
        }
    }

    internal enum LogLevel { Info, Ok, Warn, Error, Step }

    internal static class Log
    {
        private static readonly object Gate = new object();
        private static string _path;
        private static string _title = AppInfo.Product;
        private static bool _console = true;
        private static Action<string, LogLevel> _sink;
        private static string _lastError = "";

        public static string LastError { get { return _lastError; } }
        public static string Path_ { get { return _path; } }

        public static void Init(string path, string title, bool console)
        {
            lock (Gate)
            {
                _path = path;
                _title = title;
                _console = console;
                if (!string.IsNullOrEmpty(path))
                {
                    try
                    {
                        string dir = System.IO.Path.GetDirectoryName(path);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        try
                        {
                            var info = new FileInfo(path);
                            if (info.Exists && info.Length > 4 * 1024 * 1024)
                            {
                                string old = path + ".1";
                                try { if (File.Exists(old)) File.Delete(old); } catch { }
                                File.Move(path, old);
                            }
                        }
                        catch { }
                        File.AppendAllText(path, "=== " + title + " " + Util.Now() + " ===\r\n", new UTF8Encoding(false));
                    }
                    catch { _path = null; }
                }
            }
        }

        public static void SetSink(Action<string, LogLevel> sink) { _sink = sink; }

        public static void Write(string message, LogLevel level)
        {
            string prefix;
            switch (level)
            {
                case LogLevel.Ok: prefix = "[ OK ]"; break;
                case LogLevel.Warn: prefix = "[WARN]"; break;
                case LogLevel.Error: prefix = "[FAIL]"; break;
                case LogLevel.Step: prefix = "====>"; break;
                default: prefix = "[ -- ]"; break;
            }
            if (level == LogLevel.Error) _lastError = message;
            string stamp = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            string line = prefix + " " + message;
            lock (Gate)
            {
                if (_console)
                {
                    try
                    {
                        Console.WriteLine(line);
                    }
                    catch { }
                }
                if (!string.IsNullOrEmpty(_path))
                {
                    try { File.AppendAllText(_path, stamp + "  " + line + "\r\n", new UTF8Encoding(false)); }
                    catch { }
                }
            }
            Action<string, LogLevel> sink = _sink;
            if (sink != null)
            {
                try { sink(line, level); } catch { }
            }
        }

        public static void Info(string message) { Write(message, LogLevel.Info); }
        public static void Ok(string message) { Write(message, LogLevel.Ok); }
        public static void Warn(string message) { Write(message, LogLevel.Warn); }
        public static void Error(string message) { Write(message, LogLevel.Error); }
        public static void Step(string message) { Write(message, LogLevel.Step); }
        public static void Section(string title) { Write("--- " + title + " ---", LogLevel.Step); }
    }

    internal sealed class ProcessResult
    {
        public int ExitCode;
        public string StdOut = "";
        public string StdErr = "";
        public bool TimedOut;

        public bool Ok { get { return ExitCode == 0 && !TimedOut; } }
        public string Output { get { return (StdOut + " " + StdErr).Trim(); } }
    }

    internal static class Shell
    {
        public static ProcessResult Run(string fileName, string arguments, int timeoutMs)
        {
            var result = new ProcessResult();
            try
            {
                var info = new ProcessStartInfo(fileName, arguments);
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                info.StandardOutputEncoding = Encoding.UTF8;
                info.StandardErrorEncoding = Encoding.UTF8;
                using (var process = new Process())
                {
                    process.StartInfo = info;
                    process.Start();
                    var stdout = new StringBuilder();
                    var stderr = new StringBuilder();
                    var done = new ManualResetEventSlim(false);
                    Thread readerOut = new Thread(delegate()
                    {
                        try { stdout.Append(process.StandardOutput.ReadToEnd()); } catch { }
                        done.Set();
                    });
                    Thread readerErr = new Thread(delegate()
                    {
                        try { stderr.Append(process.StandardError.ReadToEnd()); } catch { }
                    });
                    readerOut.IsBackground = true;
                    readerErr.IsBackground = true;
                    readerErr.Start();
                    readerOut.Start();

                    // A dedicated thread calling Kill() while another thread sits in
                    // WaitForExit() can deadlock inside System.Diagnostics.Process.
                    // Poll the exit flag instead: every operation is bounded and the
                    // same thread owns the kill.
                    var watch = Stopwatch.StartNew();
                    while (!process.HasExited && watch.ElapsedMilliseconds < Math.Max(1000, timeoutMs))
                        Thread.Sleep(40);
                    if (!process.HasExited)
                    {
                        result.TimedOut = true;
                        try { process.Kill(); } catch { }
                        var killWatch = Stopwatch.StartNew();
                        while (!process.HasExited && killWatch.ElapsedMilliseconds < 2000)
                            Thread.Sleep(40);
                    }
                    done.Wait(1000);
                    result.ExitCode = result.TimedOut ? -1 : (process.HasExited ? process.ExitCode : -1);
                    result.StdOut = stdout.ToString();
                    result.StdErr = stderr.ToString();
                }
            }
            catch (Exception ex)
            {
                result.ExitCode = -1;
                result.StdErr = ex.Message;
            }
            return result;
        }

        public static ProcessResult Run(string fileName, string arguments) { return Run(fileName, arguments, 30000); }

        public static Process StartHidden(string fileName, string arguments)
        {
            var info = new ProcessStartInfo(fileName, arguments);
            // ShellExecute starts a detached process: the child does not inherit the
            // caller's stdout handle, so a CLI that spawns the host/frag proxy can exit
            // immediately instead of waiting for an open pipe.
            info.UseShellExecute = true;
            info.CreateNoWindow = true;
            info.WindowStyle = ProcessWindowStyle.Hidden;
            try
            {
                string directory = Path.GetDirectoryName(fileName);
                if (!string.IsNullOrEmpty(directory)) info.WorkingDirectory = directory;
            }
            catch { }
            return Process.Start(info);
        }

        public static bool StartElevated(string fileName, string arguments, out int exitCode)
        {
            exitCode = -1;
            try
            {
                var info = new ProcessStartInfo(fileName, arguments);
                info.UseShellExecute = true;
                info.Verb = "runas";
                using (var process = Process.Start(info))
                {
                    if (process == null) return false;
                    process.WaitForExit();
                    exitCode = process.ExitCode;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string Quote(string value)
        {
            if (string.IsNullOrEmpty(value)) return "\"\"";
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }

    internal static class Native
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(uint processId);

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AllocConsole();

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern IntPtr GetConsoleWindow();

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool SetProcessDPIAware();

        public static bool IsAdmin()
        {
            try
            {
                var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public static int CurrentProcessId
        {
            get { return Process.GetCurrentProcess().Id; }
        }

        public static void AttachParentConsole()
        {
            try
            {
                if (GetConsoleWindow() != IntPtr.Zero) return;
                if (!AttachConsole(0xFFFFFFFF)) AllocConsole();
            }
            catch { }
        }

        public static void UseDpiAware() { try { SetProcessDPIAware(); } catch { } }
    }

    internal static class Elevation
    {
        /// <summary>
        /// Re-runs the current executable with UAC and waits for the elevated copy.
        /// Returns the elevated exit code, or -1 when the user cancelled.
        /// </summary>
        public static int Relaunch(string[] args)
        {
            var builder = new StringBuilder();
            for (int i = 1; i < args.Length; i++)
            {
                if (builder.Length > 0) builder.Append(' ');
                builder.Append(Shell.Quote(args[i]));
            }
            if (builder.Length > 0) builder.Append(' ');
            builder.Append("--elevated");

            int code;
            if (!Shell.StartElevated(Paths.AppDir + "\\" + AppInfo.EngineFile, builder.ToString(), out code))
            {
                Log.Warn("Yönetici izni alınamadı; işlem iptal edildi.");
                return -1;
            }
            return code;
        }
    }

    internal static class Util
    {
        public static string Now() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); }
        public static string IsoNow() { return DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture); }
        public static long UnixNow() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) return "—";
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double value = bytes;
            string[] units = new string[] { "KB", "MB", "GB", "TB" };
            for (int i = 0; i < units.Length; i++)
            {
                value /= 1024.0;
                if (value < 1024 || i == units.Length - 1)
                {
                    if (value >= 100) return value.ToString("0", CultureInfo.InvariantCulture) + " " + units[i];
                    if (value >= 10) return value.ToString("0.0", CultureInfo.InvariantCulture) + " " + units[i];
                    return value.ToString("0.00", CultureInfo.InvariantCulture) + " " + units[i];
                }
            }
            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }

        public static string FormatRate(long bytesPerSecond)
        {
            return FormatBytes(bytesPerSecond) + "/s";
        }

        public static string FormatDuration(long seconds)
        {
            if (seconds < 0) seconds = 0;
            long hours = seconds / 3600;
            long minutes = (seconds % 3600) / 60;
            long secs = seconds % 60;
            if (hours > 0) return hours.ToString(CultureInfo.InvariantCulture) + "s " + minutes.ToString("00", CultureInfo.InvariantCulture) + "d";
            if (minutes > 0) return minutes.ToString(CultureInfo.InvariantCulture) + "d " + secs.ToString("00", CultureInfo.InvariantCulture) + "s";
            return secs.ToString(CultureInfo.InvariantCulture) + " sn";
        }

        public static string Sha1Hex(string text)
        {
            using (var sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""));
                var builder = new StringBuilder();
                foreach (byte b in hash) builder.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return builder.ToString();
            }
        }

        public static string Sha256File(string path)
        {
            try
            {
                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(path))
                {
                    byte[] hash = sha.ComputeHash(stream);
                    var builder = new StringBuilder();
                    foreach (byte b in hash) builder.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                    return builder.ToString();
                }
            }
            catch { return ""; }
        }

        public static string EscapeRegex(string path)
        {
            var builder = new StringBuilder();
            foreach (char c in path ?? "")
            {
                if ("\\.^$|?*+()[]{}".IndexOf(c) >= 0) builder.Append('\\');
                builder.Append(c);
            }
            return builder.ToString();
        }

        public static string SafeFileName(string value)
        {
            if (string.IsNullOrEmpty(value)) return "app";
            var builder = new StringBuilder();
            foreach (char c in value)
            {
                if (char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_') builder.Append(c);
                else builder.Append('_');
            }
            return builder.ToString();
        }

        public static string VersionLabel() { return "v" + AppInfo.Version; }

        public static bool IsValidIpv4(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            string[] parts = value.Split('.');
            if (parts.Length != 4) return false;
            foreach (string part in parts)
            {
                int number;
                if (!int.TryParse(part, out number) || number < 0 || number > 255) return false;
            }
            System.Net.IPAddress address;
            return System.Net.IPAddress.TryParse(value, out address) &&
                   address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
        }

        public static int CompareVersions(string left, string right)
        {
            string[] a = (left ?? "").TrimStart('v', 'V').Split('.');
            string[] b = (right ?? "").TrimStart('v', 'V').Split('.');
            int count = Math.Max(a.Length, b.Length);
            for (int i = 0; i < count; i++)
            {
                int x = 0, y = 0;
                if (i < a.Length) int.TryParse(a[i], out x);
                if (i < b.Length) int.TryParse(b[i], out y);
                if (x != y) return x < y ? -1 : 1;
            }
            return 0;
        }

        public static string ReadTail(string path, int maxBytes)
        {
            try
            {
                if (!File.Exists(path)) return "";
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long length = stream.Length;
                    long start = Math.Max(0, length - maxBytes);
                    stream.Seek(start, SeekOrigin.Begin);
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        return reader.ReadToEnd();
                    }
                }
            }
            catch { return ""; }
        }

        public static List<string> TailLines(string path, int count)
        {
            var lines = new List<string>();
            string text = ReadTail(path, Math.Max(16 * 1024, count * 400));
            if (text.Length == 0) return lines;
            string[] all = text.Replace("\r\n", "\n").Split('\n');
            int start = Math.Max(0, all.Length - count);
            for (int i = start; i < all.Length; i++)
            {
                if (all[i].Length > 0) lines.Add(all[i]);
            }
            return lines;
        }

        public static string Truncate(string value, int length)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.Length <= length) return value;
            return value.Substring(0, Math.Max(0, length - 1)) + "…";
        }

        public static object[] ToObjectArray(IEnumerable<string> values)
        {
            var list = new List<object>();
            foreach (string value in values) list.Add(value);
            return list.ToArray();
        }

        public static List<string> Dedupe(IEnumerable<string> values)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();
            foreach (string value in values)
            {
                if (string.IsNullOrEmpty(value)) continue;
                string trimmed = value.Trim();
                if (trimmed.Length == 0 || seen.Contains(trimmed)) continue;
                seen.Add(trimmed);
                result.Add(trimmed);
            }
            return result;
        }
    }
}


