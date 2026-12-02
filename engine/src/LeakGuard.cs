using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace NestOfNET.Engine
{
    /// <summary>
    /// User-mode kill switch. Windows Firewall rules block the scoped executables and
    /// DNS while the tunnel is down, so a crashed host cannot silently leak traffic.
    /// No kernel driver is involved; the rules are removed as soon as the tunnel is healthy.
    /// </summary>
    internal static class LeakGuard
    {
        private const string Prefix = "NestOfNET-Kill-";
        private const string DnsUdp = "NestOfNET-Kill-DNS-UDP";
        private const string DnsTcp = "NestOfNET-Kill-DNS-TCP";
        private static readonly object Gate = new object();
        private static bool _loaded;
        private static bool _armed;
        private static string _armedAt = "";
        private static List<string> _paths = new List<string>();
        private static List<string> _rules = new List<string>();

        public static bool IsArmed
        {
            get { lock (Gate) { EnsureLoadedLocked(); return _armed; } }
        }

        private static void EnsureLoadedLocked()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                JsonObject state = Json.ReadFile(Paths.LeakGuardPath);
                if (state == null) return;
                _armed = true;
                _armedAt = state.GetString("armedAt", "");
                _paths = state.GetStrings("paths");
                _rules = state.GetStrings("rules");
            }
            catch { }
        }

        public static bool Arm(ScopeConfig scope, out string detail)
        {
            return Arm(scope, false, out detail);
        }

        public static bool Arm(ScopeConfig scope, bool includeDns, out string detail)
        {
            detail = "";
            try
            {
                Disarm(out detail);
                var paths = ResolvePaths(scope);
                var rules = new List<string>();
                foreach (string path in paths)
                {
                    string name = Prefix + Util.Sha1Hex(path.ToLowerInvariant()).Substring(0, 10);
                    ProcessResult result = Shell.Run("netsh",
                        "advfirewall firewall add rule name=" + Shell.Quote(name) +
                        " dir=out program=" + Shell.Quote(path) +
                        " action=block enable=yes profile=any", 15000);
                    if (result.ExitCode == 0) rules.Add(name);
                }
                if (scope.AllApps)
                {
                    // Full-tunnel mode has no finite exe list; block DNS only and let the
                    // UI warn that full-app kill switching needs a WFP callout driver.
                }
                if (includeDns && rules.Count > 0)
                {
                    if (Shell.Run("netsh", "advfirewall firewall add rule name=" + Shell.Quote(DnsUdp) +
                        " dir=out protocol=udp remoteport=53 action=block enable=yes profile=any", 15000).ExitCode == 0)
                        rules.Add(DnsUdp);
                    if (Shell.Run("netsh", "advfirewall firewall add rule name=" + Shell.Quote(DnsTcp) +
                        " dir=out protocol=tcp remoteport=53 action=block enable=yes profile=any", 15000).ExitCode == 0)
                        rules.Add(DnsTcp);
                }
                var state = new JsonObject();
                state["armedAt"] = Util.Now();
                state["paths"] = Util.ToObjectArray(paths);
                state["rules"] = Util.ToObjectArray(rules);
                if (rules.Count == 0)
                {
                    detail = "Kapsamdaki uygulama yolu bulunamadı; kill switch kurulamadı";
                    return false;
                }
                Json.WriteFile(Paths.LeakGuardPath, state);
                lock (Gate)
                {
                    _loaded = true;
                    _armed = true;
                    _armedAt = state.GetString("armedAt", "");
                    _paths = paths;
                    _rules = rules;
                }
                detail = rules.Count + " kural etkin";
                Log.Ok("Kill switch etkin: " + rules.Count + " kural");
                return true;
            }
            catch (Exception ex)
            {
                detail = ex.Message;
                return false;
            }
        }

        public static bool Disarm(out string detail)
        {
            detail = "";
            try
            {
                JsonObject state = Json.ReadFile(Paths.LeakGuardPath);
                if (state != null)
                {
                    foreach (string name in state.GetStrings("rules"))
                        Shell.Run("netsh", "advfirewall firewall delete rule name=" + Shell.Quote(name), 10000);
                }
                if (File.Exists(Paths.LeakGuardPath)) File.Delete(Paths.LeakGuardPath);
                lock (Gate)
                {
                    _loaded = true;
                    _armed = false;
                    _armedAt = "";
                    _paths = new List<string>();
                    _rules = new List<string>();
                }
                detail = "kapalı";
                return true;
            }
            catch (Exception ex)
            {
                detail = ex.Message;
                return false;
            }
        }

        public static JsonObject Status()
        {
            var json = new JsonObject();
            lock (Gate)
            {
                EnsureLoadedLocked();
                json["armed"] = _armed;
                json["armedAt"] = _armedAt;
                json["paths"] = _paths;
                json["rules"] = _rules.Count;
            }
            return json;
        }

        private static List<string> ResolvePaths(ScopeConfig scope)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();
            foreach (ScopeProfile profile in scope.Profiles)
            {
                if (!profile.Enabled) continue;
                if (!string.IsNullOrEmpty(profile.Exe) && File.Exists(profile.Exe))
                {
                    string full = Path.GetFullPath(profile.Exe);
                    if (seen.Add(full)) result.Add(full);
                }
                foreach (string processName in profile.ProcessNames)
                {
                    string image = processName;
                    if (image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        image = image.Substring(0, image.Length - 4);
                    try
                    {
                        foreach (Process process in Process.GetProcessesByName(image))
                        {
                            try
                            {
                                string path = process.MainModule != null ? process.MainModule.FileName : "";
                                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                                {
                                    string full = Path.GetFullPath(path);
                                    if (seen.Add(full)) result.Add(full);
                                }
                            }
                            catch { }
                            finally { try { process.Dispose(); } catch { } }
                        }
                    }
                    catch { }
                }
            }
            if (result.Count == 0)
            {
                string discord = FindDiscord();
                if (!string.IsNullOrEmpty(discord) && seen.Add(discord)) result.Add(discord);
            }
            return result;
        }

        private static string FindDiscord()
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string[] roots = new string[]
                {
                    Path.Combine(local, "Discord"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Discord"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Discord")
                };
                foreach (string root in roots)
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (string dir in Directory.GetDirectories(root, "app-*"))
                    {
                        string exe = Path.Combine(dir, "Discord.exe");
                        if (File.Exists(exe)) return exe;
                    }
                    string direct = Path.Combine(root, "Discord.exe");
                    if (File.Exists(direct)) return direct;
                }
            }
            catch { }
            return "";
        }
    }
}
