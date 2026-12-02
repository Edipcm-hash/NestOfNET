using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;

namespace NestOfNET.Engine
{
    internal sealed class PausedApp
    {
        public string App = "";
        public string DataDir = "";
        public List<string> Tasks = new List<string>();
        public List<string> Running = new List<string>();

        public JsonObject ToJson()
        {
            var json = new JsonObject();
            json["app"] = App;
            json["dataDir"] = DataDir;
            json["tasks"] = Util.ToObjectArray(Tasks);
            json["running"] = Util.ToObjectArray(Running);
            return json;
        }

        public static PausedApp FromJson(JsonObject json)
        {
            if (json == null) return null;
            var paused = new PausedApp();
            paused.App = json.GetString("app", "");
            paused.DataDir = json.GetString("dataDir", "");
            paused.Tasks = json.GetStrings("tasks");
            paused.Running = json.GetStrings("running");
            return paused;
        }
    }

    internal static class SystemAccess
    {
        public static readonly string[] OldAppTasks = new string[]
        {
            "DiscordOnlyTunnel", "WarpCordFrag", "WarpCordHeal",
            "NetCordTunnel", "NetCordFrag", "NetCordHeal"
        };

        public static void EnsureDataDirectory()
        {
            Paths.EnsureDirectories();
            try
            {
                Directory.CreateDirectory(Paths.DataDir);
                Directory.CreateDirectory(Paths.ProbeDir);
                Directory.CreateDirectory(Paths.EngineCacheDir);
            }
            catch { }
        }

        public static void ProtectSecret(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                Shell.Run("icacls", Shell.Quote(path) + " /inheritance:r /grant:r \"SYSTEM:F\" \"Administrators:F\"", 15000);
            }
            catch { }
        }

        public static void AllowUsersRead(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                Shell.Run("icacls", Shell.Quote(path) + " /grant \"Users:R\"", 10000);
            }
            catch { }
        }

        // ------------------------------------------------------------- service --
        public static bool ServiceExists()
        {
            try { return Shell.Run("sc", "query " + AppInfo.ServiceName, 10000).ExitCode == 0; }
            catch { return false; }
        }

        public static bool ServiceRunning()
        {
            try
            {
                ProcessResult result = Shell.Run("sc", "query " + AppInfo.ServiceName, 10000);
                return result.ExitCode == 0 &&
                       result.StdOut.IndexOf("RUNNING", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        public static bool InstallService()
        {
            try
            {
                string engine = EnginePath();
                if (!File.Exists(engine)) { Log.Warn("Servis ikilisi yok: " + engine); return false; }
                StopService();
                Shell.Run("sc", "delete " + AppInfo.ServiceName, 15000);
                string binPath = "\"" + engine + "\" --service";
                ProcessResult create = Shell.Run("sc",
                    "create " + AppInfo.ServiceName +
                    " binPath= " + Shell.Quote(binPath) +
                    " start= auto DisplayName= " + Shell.Quote("NestOfNET Tunnel") +
                    " obj= LocalSystem", 30000);
                if (create.ExitCode != 0)
                {
                    Log.Warn("Servis olusturulamadi: " + create.Output);
                    return false;
                }
                Shell.Run("sc", "description " + AppInfo.ServiceName + " " +
                    Shell.Quote("NestOfNET split tunnel - NestCore service"), 10000);
                Shell.Run("sc", "failure " + AppInfo.ServiceName +
                    " reset= 86400 actions= restart/5000/restart/15000/restart/30000", 10000);
                Shell.Run("sc", "sidtype " + AppInfo.ServiceName + " unrestricted", 10000);
                Log.Ok("NestOfNET servisi kuruldu");
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Servis kurulumu: " + ex.Message);
                return false;
            }
        }

        public static bool StartService()
        {
            try
            {
                if (!ServiceExists()) return false;
                ProcessResult result = Shell.Run("sc", "start " + AppInfo.ServiceName, 30000);
                return result.ExitCode == 0 || ServiceRunning();
            }
            catch { return false; }
        }

        public static bool StopService()
        {
            try
            {
                if (!ServiceExists()) return false;
                Shell.Run("sc", "stop " + AppInfo.ServiceName, 30000);
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 20000 && ServiceRunning()) Thread.Sleep(250);
                return !ServiceRunning();
            }
            catch { return false; }
        }

        public static bool DeleteService()
        {
            try
            {
                StopService();
                Shell.Run("sc", "delete " + AppInfo.ServiceName, 15000);
                return !ServiceExists();
            }
            catch { return false; }
        }

        // ------------------------------------------------------------- tasks --
        public static bool TaskExists(string name)
        {
            ProcessResult result = Shell.Run("schtasks", "/Query /TN " + Shell.Quote(name), 10000);
            return result.ExitCode == 0;
        }

        public static bool CreateTask(string name, string arguments, string schedule, string modifier, string runAs)
        {
            var command = new StringBuilder();
            command.Append("/Create /TN ").Append(Shell.Quote(name));
            command.Append(" /TR ").Append(Shell.Quote(Shell.Quote(EnginePath()) + " " + arguments));
            command.Append(" /SC ").Append(schedule);
            if (!string.IsNullOrEmpty(modifier)) command.Append(" /MO ").Append(modifier);
            command.Append(" /RU ").Append(string.IsNullOrEmpty(runAs) ? "SYSTEM" : runAs);
            command.Append(" /RL HIGHEST /F");
            ProcessResult result = Shell.Run("schtasks", command.ToString(), 30000);
            if (!result.Ok)
            {
                Log.Warn("Görev oluşturulamadı (" + name + "): " + result.Output);
                return false;
            }
            return true;
        }

        public static bool CreateHostTask()
        {
            try
            {
                DeleteTask(AppInfo.TaskHost);
                string arguments = "--host --boot --no-elevate";
                ProcessResult result = Shell.Run("schtasks",
                    "/Create /TN " + Shell.Quote(AppInfo.TaskHost) +
                    " /TR " + Shell.Quote(Shell.Quote(EnginePath()) + " " + arguments) +
                    " /SC ONSTART /DELAY 0000:20 /RU SYSTEM /RL HIGHEST /F", 30000);
                if (!result.Ok)
                {
                    // Some Windows builds reject /DELAY; retry without it.
                    result = Shell.Run("schtasks",
                        "/Create /TN " + Shell.Quote(AppInfo.TaskHost) +
                        " /TR " + Shell.Quote(Shell.Quote(EnginePath()) + " " + arguments) +
                        " /SC ONSTART /RU SYSTEM /RL HIGHEST /F", 30000);
                }
                if (!result.Ok)
                {
                    Log.Warn("Ana görev oluşturulamadı: " + result.Output);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Ana görev hatası: " + ex.Message);
                return false;
            }
        }

        public static bool CreateGuardTask()
        {
            try
            {
                DeleteTask(AppInfo.TaskGuard);
                ProcessResult result = Shell.Run("schtasks",
                    "/Create /TN " + Shell.Quote(AppInfo.TaskGuard) +
                    " /TR " + Shell.Quote(Shell.Quote(EnginePath()) + " --guard --no-elevate") +
                    " /SC MINUTE /MO 5 /RU SYSTEM /RL HIGHEST /F", 30000);
                if (!result.Ok)
                {
                    Log.Warn("Koruyucu görev oluşturulamadı: " + result.Output);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Koruyucu görev hatası: " + ex.Message);
                return false;
            }
        }

        public static bool RunTask(string name)
        {
            try { return Shell.Run("schtasks", "/Run /TN " + Shell.Quote(name), 15000).ExitCode == 0; }
            catch { return false; }
        }

        public static bool EnableTask(string name)
        {
            try { return Shell.Run("schtasks", "/Change /TN " + Shell.Quote(name) + " /ENABLE", 10000).ExitCode == 0; }
            catch { return false; }
        }

        public static bool DisableTask(string name)
        {
            try { return Shell.Run("schtasks", "/Change /TN " + Shell.Quote(name) + " /DISABLE", 10000).ExitCode == 0; }
            catch { return false; }
        }

        public static bool DeleteTask(string name)
        {
            try { return Shell.Run("schtasks", "/Delete /TN " + Shell.Quote(name) + " /F", 10000).ExitCode == 0; }
            catch { return false; }
        }

        public static string EnginePath()
        {
            string installed = Path.Combine(Paths.DataDir, AppInfo.EngineFile);
            if (File.Exists(installed)) return installed;
            string beside = Path.Combine(Paths.AppDir, AppInfo.EngineFile);
            if (File.Exists(beside)) return beside;
            return Path.Combine(Paths.EngineCacheDir, AppInfo.EngineFile);
        }

        // ---------------------------------------------------------- processes --
        public static List<Process> FindProcessesByPath(string fragment)
        {
            var result = new List<Process>();
            foreach (Process process in Process.GetProcesses())
            {
                try
                {
                    string path = process.MainModule != null ? process.MainModule.FileName : "";
                    if (!string.IsNullOrEmpty(path) &&
                        path.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0)
                        result.Add(process);
                    else
                        process.Dispose();
                }
                catch { try { process.Dispose(); } catch { } }
            }
            return result;
        }

        public static bool ProcessByPathRunning(string fragment)
        {
            List<Process> found = FindProcessesByPath(fragment);
            bool running = found.Count > 0;
            foreach (Process process in found) process.Dispose();
            return running;
        }

        public static void KillProcessesByPath(string fragment, int timeoutMs)
        {
            List<Process> found = FindProcessesByPath(fragment);
            foreach (Process process in found)
            {
                try
                {
                    if (!process.HasExited) process.Kill();
                    process.WaitForExit(Math.Max(500, timeoutMs / Math.Max(1, found.Count)));
                }
                catch { }
                finally { try { process.Dispose(); } catch { } }
            }
        }

        public static bool IsEngineProcess(Process process)
        {
            try
            {
                return string.Equals(process.ProcessName + ".exe", AppInfo.EngineFile, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static void StopOurRuntime()
        {
            // The host kills its own children; this is the last-resort cleanup path.
            foreach (Process process in Process.GetProcesses())
            {
                try
                {
                    if (process.MainModule == null) { process.Dispose(); continue; }
                    string path = process.MainModule.FileName;
                    if (path.StartsWith(Paths.DataDir, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.Equals(Path.GetFileName(path), AppInfo.EngineFile, StringComparison.OrdinalIgnoreCase) ||
                            process.Id != Native.CurrentProcessId)
                        {
                            try { process.Kill(); } catch { }
                        }
                    }
                }
                catch { }
                finally { try { process.Dispose(); } catch { } }
            }
        }

        public static bool OldAppsRunning()
        {
            return ProcessByPathRunning(@"C:\ProgramData\DiscordTunnel") ||
                   ProcessByPathRunning(@"C:\ProgramData\NetCord") ||
                   Network.TunPresent("WarpCord") || Network.TunPresent("NetCord");
        }

        // ----------------------------------------------------------- takeover --
        public static List<PausedApp> PauseOldApps(out List<string> notes)
        {
            notes = new List<string>();
            var paused = new List<PausedApp>();

            var warpcord = new PausedApp
            {
                App = "WarpCord",
                DataDir = @"C:\ProgramData\DiscordTunnel",
                Tasks = new List<string>(new string[] { "DiscordOnlyTunnel", "WarpCordFrag", "WarpCordHeal" })
            };
            var netcord = new PausedApp
            {
                App = "NetCord",
                DataDir = @"C:\ProgramData\NetCord",
                Tasks = new List<string>(new string[] { "NetCordTunnel", "NetCordFrag", "NetCordHeal" })
            };

            foreach (PausedApp app in new PausedApp[] { warpcord, netcord })
            {
                bool any = false;
                foreach (string task in app.Tasks)
                {
                    if (!TaskExists(task)) continue;
                    any = true;
                    if (ProcessByPathRunning(app.DataDir)) app.Running.Add(task);
                    DisableTask(task);
                }
                if (!any) continue;

                KillProcessesByPath(app.DataDir, 8000);
                paused.Add(app);
                notes.Add(app.App + " görevleri duraklatıldı");
                Log.Ok(app.App + " görevleri NestOfNET için duraklatıldı (silinmedi)");
            }

            if (paused.Count > 0)
            {
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 8000)
                {
                    bool anyTun = Network.TunPresent("WarpCord") || Network.TunPresent("NetCord") ||
                                  Network.TunPresent("WarpCord sing-tun") || Network.TunPresent("NetCord sing-tun");
                    if (!anyTun) break;
                    Thread.Sleep(250);
                }
            }
            return paused;
        }

        public static void RestoreOldApps(List<PausedApp> paused, out List<string> notes)
        {
            notes = new List<string>();
            if (paused == null) return;
            foreach (PausedApp app in paused)
            {
                if (app == null) continue;
                foreach (string task in app.Tasks) EnableTask(task);
                var start = new List<string>(app.Running);
                if (start.Count == 0)
                {
                    // The previous takeover may have seen the old tasks already paused.
                    // Start the app's tunnel and frag tasks so the machine is not left
                    // without the tunnel the user had before NestOfNET.
                    foreach (string task in app.Tasks)
                    {
                        if (task.EndsWith("Tunnel", StringComparison.OrdinalIgnoreCase) ||
                            task.EndsWith("Frag", StringComparison.OrdinalIgnoreCase))
                        {
                            if (TaskExists(task)) start.Add(task);
                        }
                    }
                }
                foreach (string task in start)
                {
                    if (RunTask(task)) notes.Add(app.App + " görevi yeniden başlatıldı: " + task);
                }
                notes.Add(app.App + " görevleri geri açıldı");
                Log.Ok(app.App + " görevleri geri açıldı");
            }
        }

        // ---------------------------------------------------------- firewall --
        public static void AddFirewallRules()
        {
            string engine = EnginePath();
            string[] programs = new string[] { engine, Paths.CableExePath, Paths.SingBoxPath };
            foreach (string program in programs)
            {
                if (!File.Exists(program)) continue;
                string name = AppInfo.FirewallPrefix + " " + Path.GetFileName(program);
                Shell.Run("netsh", "advfirewall firewall delete rule name=" + Shell.Quote(name), 10000);
                Shell.Run("netsh", "advfirewall firewall add rule name=" + Shell.Quote(name) +
                          " dir=in program=" + Shell.Quote(program) + " action=allow profile=any", 15000);
                Shell.Run("netsh", "advfirewall firewall add rule name=" + Shell.Quote(name) +
                          " dir=out program=" + Shell.Quote(program) + " action=allow profile=any", 15000);
            }
        }

        public static void RemoveFirewallRules()
        {
            foreach (string suffix in new string[] { AppInfo.EngineFile, "cable.exe", "usque.exe", "sing-box.exe" })
            {
                Shell.Run("netsh", "advfirewall firewall delete rule name=" +
                          Shell.Quote(AppInfo.FirewallPrefix + " " + suffix), 10000);
            }
        }

        /// <summary>
        /// Removes every rule whose visible name starts with NestOfNET, including kill
        /// switch rules that may be left behind if a previous process was killed.
        /// </summary>
        public static void RemoveAllFirewallRules()
        {
            RemoveFirewallRules();
            try
            {
                ProcessResult show = Shell.Run("netsh", "advfirewall firewall show rule name=all", 30000);
                if (string.IsNullOrEmpty(show.StdOut)) return;
                foreach (string raw in show.StdOut.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None))
                {
                    int colon = raw.IndexOf(':');
                    if (colon <= 0) continue;
                    string name = raw.Substring(colon + 1).Trim();
                    if (!name.StartsWith(AppInfo.FirewallPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.Length > 200) continue;
                    Shell.Run("netsh", "advfirewall firewall delete rule name=" + Shell.Quote(name), 10000);
                }
            }
            catch { }
        }

        /// <summary>
        /// Best-effort removal of the TUN adapter and its routes after Cable Engine stops.
        /// Cable normally cleans up; this handles a crash or a half-removed adapter.
        /// </summary>
        public static void RemoveTunLeftovers()
        {
            try
            {
                Shell.Run("netsh", "interface set interface name=" + Shell.Quote(AppInfo.TunName) + " admin=disable", 12000);
            }
            catch { }
            try
            {
                string script =
                    "$ErrorActionPreference='SilentlyContinue';" +
                    "Get-NetRoute -InterfaceAlias '" + AppInfo.TunName + "' | Remove-NetRoute -Confirm:$false;" +
                    "Get-PnpDevice -FriendlyName '" + AppInfo.TunName + "' | ForEach-Object { pnputil /remove-device $_.InstanceId | Out-Null }";
                Shell.Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command " + Shell.Quote(script), 30000);
            }
            catch { }
        }

        // ---------------------------------------------------------- binaries --
        public static string RepoRoot()
        {
            // dist\NestOfNET.Engine.exe -> nestofnet; a copied exe has no repo.
            string dir = Paths.AppDir;
            for (int i = 0; i < 4 && !string.IsNullOrEmpty(dir); i++)
            {
                if (File.Exists(Path.Combine(dir, "build.ps1")) &&
                    Directory.Exists(Path.Combine(dir, "engine"))) return dir;
                dir = Path.GetDirectoryName(dir);
            }
            return "";
        }

        public static string FindExistingSingBox()
        {
            string[] candidates = new string[]
            {
                Paths.SingBoxPath,
                Path.Combine(Paths.AppDir, "sing-box.exe"),
                Path.Combine(Paths.AppDir, "bin", "sing-box.exe"),
                Path.Combine(Paths.AppDir, "..", "bin", "sing-box.exe"),
                @"C:\ProgramData\DiscordTunnel\sing-box.exe",
                @"C:\ProgramData\NetCord\sing-box.exe",
            };
            foreach (string candidate in candidates)
            {
                try
                {
                    string full = Path.GetFullPath(candidate);
                    if (File.Exists(full)) return full;
                }
                catch { }
            }
            string repo = RepoRoot();
            if (!string.IsNullOrEmpty(repo))
            {
                string path = Path.Combine(repo, "bin", "sing-box.exe");
                if (File.Exists(path)) return path;
            }
            return "";
        }

        /// <summary>
        /// Deploys Cable Engine (cable.exe) and wintun.dll next to the data directory. There is
        /// no download: the engine is shipped with the app, exactly like the old scripts were.
        /// </summary>
        public static void KillStaleCable()
        {
            try
            {
                foreach (Process process in Process.GetProcessesByName("cable"))
                {
                    try
                    {
                        string path = process.MainModule != null ? process.MainModule.FileName : "";
                        if (string.Equals(path, Paths.CableExePath, StringComparison.OrdinalIgnoreCase))
                        {
                            process.Kill();
                            process.WaitForExit(4000);
                            Log.Warn("Artık kalan Cable Engine kapatıldı (PID " + process.Id + ")");
                        }
                    }
                    catch { }
                    finally { try { process.Dispose(); } catch { } }
                }
            }
            catch { }
        }

        public static bool EnsureCable(out string detail)
        {
            detail = "";
            EnsureDataDirectory();
            KillStaleCable();
            try
            {
                string source = FindCableSource();
                bool needCopy = !File.Exists(Paths.CableExePath);
                if (!needCopy && !string.IsNullOrEmpty(source))
                {
                    try { needCopy = File.GetLastWriteTimeUtc(source) > File.GetLastWriteTimeUtc(Paths.CableExePath).AddSeconds(1); } catch { }
                }
                if (needCopy)
                {
                    if (string.IsNullOrEmpty(source)) source = ExtractEmbeddedCable();
                    if (string.IsNullOrEmpty(source)) { detail = "cable.exe bulunamadı (gomulu motor yok)"; return false; }
                    if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(Paths.CableExePath), StringComparison.OrdinalIgnoreCase))
                        File.Copy(source, Paths.CableExePath, true);
                    Log.Ok("Cable Engine yerleştirildi: " + source);
                }
                if (!File.Exists(Paths.WintunPath))
                {
                    string wintun = FindExistingWintun();
                    if (string.IsNullOrEmpty(wintun)) wintun = ExtractEmbeddedWintun();
                    if (string.IsNullOrEmpty(wintun)) { detail = "wintun.dll bulunamadı"; return false; }
                    File.Copy(wintun, Paths.WintunPath, true);
                }
                return true;
            }
            catch (Exception ex)
            {
                detail = "motor hazırlanamadı: " + ex.Message;
                return false;
            }
        }

        public static string FindCableSource()
        {
            string[] candidates = new string[]
            {
                Environment.GetEnvironmentVariable("CABLE_ENGINE_EXE") ?? "",
                Paths.CableCachePath,
                Path.Combine(Paths.AppDir, "cable.exe"),
                Path.Combine(Paths.AppDir, "..", "cable.exe"),
                Path.Combine(Paths.AppDir, "bin", "cable.exe"),
                Path.Combine(Paths.AppDir, "..", "..", "cable-engine", "dist", "cable.exe"),
            };
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                try
                {
                    string full = Path.GetFullPath(candidate);
                    if (File.Exists(full)) return full;
                }
                catch { }
            }
            return "";
        }

        private static string ExtractEmbeddedCable()
        {
            try
            {
                Directory.CreateDirectory(Paths.EngineCacheDir);
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("NestOfNET.CablePayload.exe"))
                {
                    if (stream == null) return "";
                    string temp = Paths.CableCachePath + ".tmp";
                    using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None)) stream.CopyTo(file);
                    if (File.Exists(Paths.CableCachePath)) File.Delete(Paths.CableCachePath);
                    File.Move(temp, Paths.CableCachePath);
                }
                Log.Ok("Gomulu Cable Engine acildi");
                return Paths.CableCachePath;
            }
            catch (Exception ex)
            {
                Log.Warn("Gomulu Cable Engine acilamadi: " + ex.Message);
                return "";
            }
        }

        private static string ExtractEmbeddedWintun()
        {
            try
            {
                Directory.CreateDirectory(Paths.EngineCacheDir);
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("NestOfNET.WintunPayload.dll"))
                {
                    if (stream == null) return "";
                    string temp = Paths.WintunCachePath + ".tmp";
                    using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None)) stream.CopyTo(file);
                    if (File.Exists(Paths.WintunCachePath)) File.Delete(Paths.WintunCachePath);
                    File.Move(temp, Paths.WintunCachePath);
                }
                return Paths.WintunCachePath;
            }
            catch (Exception ex)
            {
                Log.Warn("Gomulu wintun acilamadi: " + ex.Message);
                return "";
            }
        }

        public static string FindExistingWintun()
        {
            string[] candidates = new string[]
            {
                Paths.WintunPath,
                Paths.WintunCachePath,
                Path.Combine(Paths.AppDir, "wintun.dll"),
                Path.Combine(Paths.AppDir, "bin", "wintun.dll"),
                @"C:\ProgramData\DiscordTunnel\wintun.dll",
                @"C:\ProgramData\NetCord\wintun.dll",
            };
            foreach (string candidate in candidates)
            {
                try
                {
                    string full = Path.GetFullPath(candidate);
                    if (File.Exists(full)) return full;
                }
                catch { }
            }
            return "";
        }

        public static bool EnsureBinaries(bool allowDownload, out string detail)
        {
            detail = "";
            EnsureDataDirectory();
            if (File.Exists(Paths.SingBoxPath) && File.Exists(Paths.WintunPath))
            {
                detail = "hazır";
                return true;
            }

            string singbox = FindExistingSingBox();
            if (!string.IsNullOrEmpty(singbox))
            {
                try
                {
                    if (!string.Equals(Path.GetFullPath(singbox), Path.GetFullPath(Paths.SingBoxPath), StringComparison.OrdinalIgnoreCase))
                        File.Copy(singbox, Paths.SingBoxPath, true);
                    Log.Ok("sing-box yerel kaynaktan alındı");
                }
                catch (Exception ex) { Log.Warn("sing-box kopyalanamadı: " + ex.Message); }
            }

            string wintun = FindExistingWintun();
            if (!string.IsNullOrEmpty(wintun))
            {
                try
                {
                    if (!string.Equals(Path.GetFullPath(wintun), Path.GetFullPath(Paths.WintunPath), StringComparison.OrdinalIgnoreCase))
                        File.Copy(wintun, Paths.WintunPath, true);
                    Log.Ok("wintun.dll yerel kaynaktan alındı");
                }
                catch (Exception ex) { Log.Warn("wintun kopyalanamadı: " + ex.Message); }
            }

            if (!File.Exists(Paths.SingBoxPath) && allowDownload)
            {
                Log.Step("sing-box indiriliyor (~33 MB)");
                if (!DownloadSingBox())
                {
                    detail = "sing-box indirilemedi";
                    return false;
                }
            }
            if (!File.Exists(Paths.WintunPath) && allowDownload)
            {
                Log.Step("wintun.dll indiriliyor");
                if (!DownloadWintun())
                {
                    detail = "wintun.dll indirilemedi";
                    return false;
                }
            }

            bool ok = File.Exists(Paths.SingBoxPath) && File.Exists(Paths.WintunPath);
            if (!ok) detail = "motor ikilileri eksik";
            else detail = "hazır";
            return ok;
        }

        private static string Arch()
        {
            string arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE");
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432")))
                arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432");
            if (string.Equals(arch, "ARM64", StringComparison.OrdinalIgnoreCase)) return "arm64";
            return "amd64";
        }

        private static bool DownloadSingBox()
        {
            string arch = Arch();
            string[] urls = new string[]
            {
                "https://github.com/SagerNet/sing-box/releases/download/v1.14.4/sing-box-1.14.4-windows-" + arch + ".zip",
                "https://github.com/SagerNet/sing-box/releases/download/v1.14.4/sing-box-1.14.4-windows-amd64.zip"
            };
            string temp = Path.Combine(Path.GetTempPath(), "nest-singbox-" + Guid.NewGuid().ToString("N") + ".zip");
            foreach (string url in urls)
            {
                try
                {
                    using (var client = new WebClient())
                    {
                        client.Headers[HttpRequestHeader.UserAgent] = "NestOfNET/1.0";
                        client.DownloadFile(url, temp);
                    }
                    using (ZipArchive archive = ZipFile.OpenRead(temp))
                    {
                        foreach (ZipArchiveEntry entry in archive.Entries)
                        {
                            if (string.Equals(Path.GetFileName(entry.FullName), "sing-box.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                ExtractTo(entry, Paths.SingBoxPath);
                                return File.Exists(Paths.SingBoxPath);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("indirme başarısız: " + ex.Message);
                }
                finally
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                }
            }
            return false;
        }

        private static bool DownloadWintun()
        {
            string url = "https://www.wintun.net/builds/wintun-0.14.1.zip";
            string temp = Path.Combine(Path.GetTempPath(), "nest-wintun-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                using (var client = new WebClient())
                {
                    client.Headers[HttpRequestHeader.UserAgent] = "NestOfNET/1.0";
                    client.DownloadFile(url, temp);
                }
                string arch = Arch() == "arm64" ? "arm64" : "amd64";
                using (ZipArchive archive = ZipFile.OpenRead(temp))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (string.Equals(Path.GetFileName(entry.FullName), "wintun.dll", StringComparison.OrdinalIgnoreCase) &&
                            entry.FullName.IndexOf("/" + arch + "/", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            ExtractTo(entry, Paths.WintunPath);
                            return File.Exists(Paths.WintunPath);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("wintun indirilemedi: " + ex.Message);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
            return false;
        }

        private static void ExtractTo(ZipArchiveEntry entry, string destination)
        {
            string directory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            entry.ExtractToFile(destination, true);
        }

        // --------------------------------------------------------- shortcut --
        public static bool CreateStartMenuShortcut(string exePath)
        {
            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Windows\Start Menu\Programs\NestOfNET");
                Directory.CreateDirectory(folder);
                string linkPath = Path.Combine(folder, "NestOfNET.lnk");
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return false;
                object shell = Activator.CreateInstance(shellType);
                object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { linkPath });
                Type linkType = link.GetType();
                linkType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { exePath });
                linkType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(exePath) });
                linkType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { exePath + ",0" });
                linkType.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "NestOfNET - tek yuva, tüm bağlantılar" });
                linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Kısayol oluşturulamadı: " + ex.Message);
                return false;
            }
        }
    }
}


