using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace NestOfNET.Engine
{
    internal static class Commands
    {
        public static int Connect(CliOptions options)
        {
            Progress.Reset();
            ScopeConfig scope = ScopeConfig.Load();
            if (!string.IsNullOrEmpty(options.ScopeFile))
            {
                JsonObject scopeJson = Json.ReadFile(options.ScopeFile);
                if (scopeJson == null)
                {
                    Console.Error.WriteLine("Kapsam dosyası okunamadı: " + options.ScopeFile);
                    return 2;
                }
                ScopeConfig parsed = ScopeConfig.FromJson(scopeJson);
                if (parsed == null)
                {
                    Console.Error.WriteLine("Kapsam dosyası geçersiz.");
                    return 2;
                }
                scope = parsed;
                scope.Validate();
            }
            if (!string.IsNullOrEmpty(options.Mode)) scope.Mode = options.Mode;
            if (scope.Mode != "auto" && scope.Mode != "warp" && scope.Mode != "dpi") scope.Mode = "auto";

            if (options.DryRun) return DryRun(scope, options);

            if (!Native.IsAdmin())
            {
                Console.Error.WriteLine("Bu işlem yönetici hakkı gerektirir.");
                return 3;
            }

            Progress.Stage("kurulum", "NestOfNET kuruluyor");
            int install = EnsureInstalled();
            if (install != 0) return install;
            scope.Save();

            ControlClient client = StartHost();
            if (client == null)
            {
                Console.Error.WriteLine("Motor başlatılamadı. Günlük: " + Paths.HostLogPath);
                return 7;
            }

            var request = new JsonObject();
            request["action"] = "connect";
            request["mode"] = scope.Mode;
            request["scope"] = scope.ToJson();
            if (!string.IsNullOrEmpty(options.Endpoint)) request["endpoint"] = options.Endpoint;
            Progress.Stage("bağlan", "Tünel kuruluyor");
            JsonObject result = client.Post(request);
            client.Dispose();

            if (result == null)
            {
                Console.Error.WriteLine("Motor yanıt vermedi.");
                return 7;
            }
            bool ok = result.GetBool("ok", false);
            string message = result.GetString("message", "");
            Progress.Result(ok, ok ? "Tünel hazır" : message);
            if (options.Json)
            {
                Console.WriteLine(Json.Serialize(result.GetObject("snapshot") ?? result, true));
            }
            else
            {
                if (ok) Console.WriteLine("Bağlandı. " + message);
                else Console.Error.WriteLine("Bağlantı başarısız: " + message);
                JsonObject snapshot = result.GetObject("snapshot");
                if (snapshot != null) PrintStatus(snapshot);
            }
            return ok ? 0 : 7;
        }

        private static int DryRun(ScopeConfig scope, CliOptions options)
        {
            string singBox = SystemAccess.FindCableSource();
            if (string.IsNullOrEmpty(singBox)) singBox = Paths.CableExePath;
            if (string.IsNullOrEmpty(singBox))
            {
                Console.Error.WriteLine("Cable Engine bulunamadı; dry-run için motor ikilisi gerekli.");
                return 5;
            }
            string mode = scope.Mode;
            WarpAccount account = null;
            EndpointCandidate endpoint = null;
            if (mode == "warp" || mode == "auto")
            {
                account = Warp.EnsureAccount(options.ForceAccount, false);
                if (account == null)
                {
                    if (mode == "warp") { Console.Error.WriteLine("WARP hesabı yok."); return 5; }
                    mode = "dpi";
                }
                else
                {
                    List<EndpointCandidate> candidates = Warp.Candidates(account, 1);
                    if (candidates.Count > 0)
                    {
                        endpoint = candidates[0];
                        if (mode == "auto") mode = "warp";
                    }
                    else if (mode == "warp") { Console.Error.WriteLine("Uç adayı yok."); return 5; }
                    else mode = "dpi";
                }
            }

            string dir = Path.Combine(Path.GetTempPath(), "nest-dryrun-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            string configPath = Path.Combine(dir, "config.json");
            JsonObject config = ConfigBuilder.Tunnel(scope, mode, account, endpoint,
                Network.FreeTcpPort(0), Network.FreeTcpPort(0), X25519.RandomHex(16),
                Path.Combine(dir, "tunnel.log"));
            ConfigBuilder.AddDiagnosticInbound(config, Network.FreeTcpPort(0), mode == "warp");
            if (!ConfigBuilder.Write(configPath, config))
            {
                Console.Error.WriteLine("Config yazılamadı.");
                return 6;
            }
            string output;
            bool ok = ConfigBuilder.Check(singBox, configPath, out output);
            var report = new JsonObject();
            report["ok"] = ok;
            report["mode"] = mode;
            report["config"] = configPath;
            report["singBox"] = singBox;
            report["check"] = output;
            report["processes"] = scope.EnabledProcessNames(mode == "warp").Count;
            report["domains"] = scope.EnabledDomains().Count;
            report["allApps"] = scope.AllApps;
            if (options.Json) Console.WriteLine(Json.Serialize(report, true));
            else
            {
                Console.WriteLine("Mod: " + mode.ToUpperInvariant());
                Console.WriteLine("Config: " + configPath);
                Console.WriteLine("motor check: " + (ok ? "geçti" : "BAŞARISIZ"));
                if (!ok) Console.WriteLine(output);
            }
            return ok ? 0 : 6;
        }

        private static int EnsureInstalled()
        {
            SystemAccess.EnsureDataDirectory();
            StopRunningHost();
            SystemAccess.StopService();
            Progress.Stage("ikili", "Motor ikilileri hazırlanıyor");
            string detail;
            if (!SystemAccess.EnsureCable(out detail))
            {
                Console.Error.WriteLine("Motor ikilileri hazırlanamadı: " + detail);
                return 5;
            }
            CopyEngineToDataDir();
            Progress.Stage("servis", "Windows servisi kuruluyor");
            bool service = SystemAccess.InstallService();
            if (!service)
            {
                Progress.Stage("görev", "Servis kurulamadı; görev yedeğine geçiliyor");
                if (!SystemAccess.CreateHostTask())
                {
                    Console.Error.WriteLine("NestOfNETHost görevi oluşturulamadı.");
                    return 3;
                }
                SystemAccess.CreateGuardTask();
            }
            else
            {
                SystemAccess.DeleteTask(AppInfo.TaskHost);
                SystemAccess.DeleteTask(AppInfo.TaskGuard);
            }
            SystemAccess.AddFirewallRules();

            EngineSettings settings = EngineSettings.Load();
            settings.Installed = true;
            if (settings.InstalledAt == 0) settings.InstalledAt = Util.UnixNow();
            settings.Save();
            LoggerInstalledState();
            return 0;
        }

        private static void CopyEngineToDataDir()
        {
            try
            {
                string source = Path.Combine(Paths.AppDir, AppInfo.EngineFile);
                string destination = Path.Combine(Paths.DataDir, AppInfo.EngineFile);
                if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                    return;
                if (!File.Exists(source)) return;
                string sourceHash = Util.Sha256File(source);
                string destinationHash = File.Exists(destination) ? Util.Sha256File(destination) : "";
                if (sourceHash == destinationHash) return;
                File.Copy(source, destination, true);
                Log.Ok("Motor ikilisi veri klasörüne kopyalandı");
            }
            catch (Exception ex)
            {
                Log.Warn("Motor kopyalanamadı: " + ex.Message);
            }
        }

        private static void LoggerInstalledState()
        {
            var state = new JsonObject();
            state["app"] = AppInfo.Product;
            state["version"] = AppInfo.Version;
            state["installed"] = true;
            state["running"] = false;
            state["healthy"] = false;
            state["state"] = "disconnected";
            state["updatedAt"] = Util.Now();
            try
            {
                Json.WriteFile(Paths.StatePath, state);
                SystemAccess.AllowUsersRead(Paths.StatePath);
            }
            catch { }
        }

        public static ControlClient StartHost()
        {
            ControlClient existing = ControlClient.Discover();
            if (existing != null) return existing;

            if (SystemAccess.ServiceExists())
            {
                SystemAccess.StartService();
                ControlClient serviceClient = ControlClient.Wait(12000);
                if (serviceClient != null) return serviceClient;
            }

            string engine = Path.Combine(Paths.DataDir, AppInfo.EngineFile);
            if (!File.Exists(engine)) engine = SystemAccess.EnginePath();
            try { Shell.StartHidden(engine, "--host --no-elevate"); } catch { }
            ControlClient started = ControlClient.Wait(20000);
            if (started != null) return started;

            if (SystemAccess.TaskExists(AppInfo.TaskHost)) SystemAccess.RunTask(AppInfo.TaskHost);
            return ControlClient.Wait(25000);
        }

        public static int Disconnect(CliOptions options)
        {
            ControlClient client = ControlClient.Discover();
            JsonObject result = null;
            if (client != null)
            {
                result = client.Command("disconnect");
                client.Dispose();
            }
            else
            {
                EngineSettings settings = EngineSettings.Load();
                StopLocalRuntime();
                List<string> notes;
                SystemAccess.RestoreOldApps(settings.PausedApps, out notes);
                settings.PausedApps = new List<PausedApp>();
                settings.Save();
                WriteStoppedState();
            }
            bool ok = result == null || result.GetBool("ok", false);
            if (options.Json)
            {
                Console.WriteLine(Json.Serialize(result ?? new JsonObject().Add("ok", ok), true));
            }
            else
            {
                Console.WriteLine(ok ? "Bağlantı kesildi." : "Bağlantı kesilemedi: " + (result == null ? "" : result.GetString("message", "")));
            }
            return ok ? 0 : 7;
        }

        private static void WriteStoppedState()
        {
            JsonObject state = Json.ReadFile(Paths.StatePath);
            if (state == null) state = new JsonObject();
            state["installed"] = true;
            state["running"] = false;
            state["healthy"] = false;
            state["state"] = "disconnected";
            state["updatedAt"] = Util.Now();
            try
            {
                Json.WriteFile(Paths.StatePath, state);
                SystemAccess.AllowUsersRead(Paths.StatePath);
            }
            catch { }
        }

        private static void StopLocalRuntime()
        {
            foreach (Process process in Process.GetProcesses())
            {
                try
                {
                    if (process.Id == Native.CurrentProcessId) { process.Dispose(); continue; }
                    if (process.MainModule == null) { process.Dispose(); continue; }
                    string path = process.MainModule.FileName;
                    if (path.StartsWith(Paths.DataDir, StringComparison.OrdinalIgnoreCase))
                    {
                        string name = Path.GetFileName(path);
                        if (string.Equals(name, "sing-box.exe", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, "cable.exe", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, AppInfo.EngineFile, StringComparison.OrdinalIgnoreCase))
                        {
                            try { process.Kill(); process.WaitForExit(3000); } catch { }
                        }
                    }
                }
                catch { }
                finally { try { process.Dispose(); } catch { } }
            }
        }

        public static int Status(CliOptions options)
        {
            JsonObject snapshot = ReadLiveSnapshot();
            bool running = snapshot.GetBool("running", false);
            if (running && !Network.TunPresent(AppInfo.TunName))
            {
                snapshot["running"] = false;
                snapshot["healthy"] = false;
                snapshot["state"] = "disconnected";
            }
            if (options.Json) Console.WriteLine(Json.Serialize(snapshot, true));
            else PrintStatus(snapshot);
            return snapshot.GetBool("healthy", false) ? 0 : 0;
        }

        public static JsonObject ReadLiveSnapshot()
        {
            ControlClient client = ControlClient.Discover();
            if (client != null)
            {
                JsonObject status = client.Get("/v1/status");
                client.Dispose();
                if (status != null) return status;
            }
            JsonObject state = Json.ReadFile(Paths.StatePath);
            if (state != null)
            {
                JsonObject host = state.GetObject("host");
                if (host == null) { host = new JsonObject(); state["host"] = host; }
                host["running"] = false;
                return state;
            }
            bool installed = SystemAccess.TaskExists(AppInfo.TaskHost) && File.Exists(Paths.CableExePath);
            var minimal = new JsonObject();
            minimal["app"] = AppInfo.Product;
            minimal["version"] = AppInfo.Version;
            minimal["engineVersion"] = AppInfo.Version;
            minimal["installed"] = installed;
            minimal["running"] = false;
            minimal["healthy"] = false;
            minimal["state"] = installed ? "disconnected" : "not_installed";
            minimal["mode"] = ScopeConfig.Load().Mode;
            minimal["modeLabel"] = "Otomatik";
            minimal["publicIp"] = "";
            minimal["updatedAt"] = Util.Now();
            minimal["host"] = new JsonObject().Add("running", false);
            return minimal;
        }

        public static void PrintStatus(JsonObject snapshot)
        {
            string state = snapshot.GetString("state", "disconnected");
            string label;
            switch (state)
            {
                case "connected": label = "SAĞLIKLI"; break;
                case "degraded": label = "SORUN VAR"; break;
                case "connecting": label = "BAĞLANIYOR"; break;
                case "not_installed": label = "KURULU DEĞİL"; break;
                default: label = "KAPALI"; break;
            }
            Console.WriteLine();
            Console.WriteLine("  NestOfNET " + AppInfo.Version + "  ·  " + label);
            Console.WriteLine("  ------------------------------------------------");
            Console.WriteLine("  Mod       : " + snapshot.GetString("modeLabel", "—"));
            JsonObject endpoint = snapshot.GetObject("endpoint");
            Console.WriteLine("  Uç        : " + (endpoint == null ? "—" :
                endpoint.GetString("address", "") + ":" + endpoint.GetInt("port", 0)));
            Console.WriteLine("  TUN       : " + (snapshot.GetObject("tun") == null ? "—" :
                (snapshot.GetObject("tun").GetBool("present", false) ? "Up" : "Down")));
            Console.WriteLine("  Gecikme   : " + (snapshot.GetObject("latency") == null ? "—" :
                snapshot.GetObject("latency").GetInt("ms", -1) + " ms"));
            Console.WriteLine("  Çıkış IP  : " + (string.IsNullOrEmpty(snapshot.GetString("publicIp", "")) ? "—" : snapshot.GetString("publicIp", "")));
            JsonObject traffic = snapshot.GetObject("traffic");
            if (traffic != null)
            {
                Console.WriteLine("  Trafik    : ↓ " + Util.FormatBytes(traffic.GetLong("rx", 0)) +
                                  "  ↑ " + Util.FormatBytes(traffic.GetLong("tx", 0)));
            }
            var paused = new List<object>();
            foreach (object item in snapshot.GetArray("pausedApps")) paused.Add(item);
            if (paused.Count > 0)
            {
                var names = new List<string>();
                foreach (object item in paused) names.Add(Convert.ToString(item));
                Console.WriteLine("  Devralınan: " + string.Join(", ", names.ToArray()));
            }
            Console.WriteLine();
        }

        public static int Repair(CliOptions options)
        {
            ControlClient client = StartHost();
            if (client == null)
            {
                Console.Error.WriteLine("Motor başlatılamadı.");
                return 7;
            }
            JsonObject result = client.Command("repair");
            client.Dispose();
            bool ok = result != null && result.GetBool("ok", false);
            if (options.Json) Console.WriteLine(Json.Serialize(result ?? new JsonObject().Add("ok", false), true));
            else Console.WriteLine(ok ? "Tünel onarıldı." : "Onarım başarısız: " + (result == null ? "" : result.GetString("message", "")));
            return ok ? 0 : 7;
        }

        public static int Uninstall(CliOptions options)
        {
            EngineSettings settings = EngineSettings.Load();
            ControlClient client = ControlClient.Discover();
            if (client != null)
            {
                client.Command("shutdown");
                client.Dispose();
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 15000)
                {
                    ControlClient probe = ControlClient.Discover();
                    if (probe == null) break;
                    probe.Dispose();
                    Thread.Sleep(400);
                }
            }
            KillHostProcess();
            StopLocalRuntime();
            SystemAccess.StopService();
            SystemAccess.DeleteService();
            List<string> notes;
            SystemAccess.RestoreOldApps(settings.PausedApps, out notes);
            SystemAccess.DeleteTask(AppInfo.TaskHost);
            SystemAccess.DeleteTask(AppInfo.TaskGuard);
            SystemAccess.RemoveFirewallRules();

            string dataDir = Paths.DataDir;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true);
                    break;
                }
                catch { Thread.Sleep(500); }
            }
            try
            {
                if (Directory.Exists(Paths.UserDir)) Directory.Delete(Paths.UserDir, true);
            }
            catch { }
            try
            {
                string shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Windows\Start Menu\Programs\NestOfNET");
                if (Directory.Exists(shortcut)) Directory.Delete(shortcut, true);
            }
            catch { }
            if (options.Json) Console.WriteLine("{\"ok\":true}");
            else Console.WriteLine("NestOfNET kaldırıldı. WarpCord/NetCord görevleri geri açıldı.");
            return 0;
        }

        public static int Purge(CliOptions options)
        {
            var report = new JsonObject();
            var steps = new List<object>();
            var errors = new List<object>();
            try
            {
                EngineSettings settings = EngineSettings.Load();

                bool serviceStopped = SystemAccess.StopService();
                bool serviceDeleted = SystemAccess.DeleteService();
                steps.Add(serviceDeleted ? "Windows servisi kaldırıldı" : "Windows servisi yok/duraklatıldı");

                ControlClient client = ControlClient.Discover();
                if (client != null)
                {
                    try { client.Command("shutdown"); } catch { }
                    client.Dispose();
                    var watch = Stopwatch.StartNew();
                    while (watch.ElapsedMilliseconds < 10000)
                    {
                        ControlClient probe = ControlClient.Discover();
                        if (probe == null) break;
                        probe.Dispose();
                        Thread.Sleep(250);
                    }
                }

                KillHostProcess();
                StopLocalRuntime();
                SystemAccess.KillStaleCable();
                steps.Add("Motor ve yardımcı süreçler kapatıldı");

                List<string> notes;
                SystemAccess.RestoreOldApps(settings.PausedApps, out notes);
                SystemAccess.DeleteTask(AppInfo.TaskHost);
                SystemAccess.DeleteTask(AppInfo.TaskGuard);
                steps.Add("WarpCord/NetCord görevleri geri açıldı");

                string leakDetail;
                LeakGuard.Disarm(out leakDetail);
                SystemAccess.RemoveAllFirewallRules();
                steps.Add("Kill switch ve güvenlik duvarı kuralları silindi");

                SystemAccess.RemoveTunLeftovers();
                steps.Add("TUN adaptörü ve rotalar temizlendi");

                DeleteDirectory(Paths.DataDir, errors, "veri");
                DeleteDirectory(Paths.UserDir, errors, "kullanıcı verisi");
                DeleteDirectory(Paths.EngineCacheDir, errors, "motor önbelleği");

                foreach (string startMenu in new string[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs", "NestOfNET"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs\NestOfNET")
                })
                {
                    try { if (Directory.Exists(startMenu)) Directory.Delete(startMenu, true); } catch { }
                }
                try
                {
                    string desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "NestOfNET.lnk");
                    if (File.Exists(desktop)) File.Delete(desktop);
                }
                catch { }

                report["serviceStopped"] = serviceStopped;
                report["serviceDeleted"] = serviceDeleted;
                report["dataDir"] = Paths.DataDir;
                report["appDir"] = Paths.AppDir;
                report["errors"] = errors;
                report["steps"] = steps;
                report["ok"] = errors.Count == 0;
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
                report["ok"] = false;
                report["error"] = ex.Message;
                report["steps"] = steps;
                report["errors"] = errors;
            }

            try { Json.WriteFile(Paths.PurgeResultPath, report); } catch { }
            if (options.Json) Console.WriteLine(Json.Serialize(report, true));
            else
            {
                foreach (object step in steps) Console.WriteLine("[ OK ] " + Convert.ToString(step));
                foreach (object error in errors) Console.WriteLine("[FAIL] " + Convert.ToString(error));
                Console.WriteLine(report.GetBool("ok", false)
                    ? "NestOfNET tamamen kapatıldı; bağlantı ve veriler kaldırıldı."
                    : "NestOfNET kaldırılamadı; hataları inceleyin.");
            }
            return report.GetBool("ok", false) ? 0 : 7;
        }

        private static void DeleteDirectory(string path, List<object> errors, string label)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                try { Directory.Delete(path, true); return; }
                catch { Thread.Sleep(400); }
            }
            errors.Add(label + " silinemedi: " + path);
        }

        private static void KillHostProcess()
        {
            try
            {
                if (!File.Exists(Paths.HostPidPath)) return;
                int pid;
                if (!int.TryParse(File.ReadAllText(Paths.HostPidPath).Trim(), out pid)) return;
                if (pid == Native.CurrentProcessId) return;
                Process process = Process.GetProcessById(pid);
                if (process != null)
                {
                    try { process.Kill(); process.WaitForExit(5000); } catch { }
                    process.Dispose();
                }
            }
            catch { }
        }

        private static void StopRunningHost()
        {
            ControlClient client = ControlClient.Discover();
            if (client != null)
            {
                try { client.Command("shutdown"); } catch { }
                client.Dispose();
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 8000)
                {
                    ControlClient probe = ControlClient.Discover();
                    if (probe == null) break;
                    probe.Dispose();
                    Thread.Sleep(250);
                }
            }
            KillHostProcess();
        }

        public static int Detect(CliOptions options)
        {
            BrowserInfo browser = BrowserDetector.Detect(options.Exe, options.List);
            if (options.Json)
            {
                if (options.List)
                {
                    var list = new List<object>();
                    foreach (BrowserCandidate candidate in browser.Candidates) list.Add(candidate.ToJson());
                    Console.WriteLine(Json.Serialize(list, true));
                }
                else
                {
                    Console.WriteLine(Json.Serialize(browser.ToJson(), true));
                }
            }
            else
            {
                if (browser.Ok)
                {
                    Console.WriteLine("Tarayıcı : " + browser.Name);
                    Console.WriteLine("Aile     : " + browser.Family);
                    Console.WriteLine("Exe      : " + browser.Exe);
                    Console.WriteLine("Kaynak   : " + browser.Source);
                }
                else
                {
                    Console.WriteLine("Tarayıcı bulunamadı: " + browser.Detail);
                    foreach (BrowserCandidate candidate in browser.Candidates)
                        Console.WriteLine("  - " + candidate.Name + "  " + candidate.Exe);
                }
            }
            return browser.Ok ? 0 : 4;
        }

        public static int Diagnose(CliOptions options)
        {
            ControlClient client = ControlClient.Discover();
            JsonObject result;
            if (client != null)
            {
                var request = new JsonObject();
                request["action"] = "diagnose";
                result = client.Post(request);
                client.Dispose();
                if (result != null && result.GetObject("diagnostics") != null) result = result.GetObject("diagnostics");
            }
            else
            {
                result = Diagnostics.Run(null, ScopeConfig.Load(), BrowserDetector.Detect("", false));
            }
            if (options.Json) Console.WriteLine(Json.Serialize(result, true));
            else
            {
                foreach (object item in result.GetArray("checks"))
                {
                    JsonObject check = item as JsonObject;
                    if (check == null) continue;
                    Console.WriteLine((check.GetBool("ok", false) ? "[ OK ] " : "[WARN] ") +
                                      check.GetString("label", "") + " · " + check.GetString("detail", ""));
                }
                Console.WriteLine();
                Console.WriteLine("Geçen: " + result.GetInt("passed", 0) + "/" + result.GetInt("total", 0));
            }
            return 0;
        }

        public static int TestEndpoints(CliOptions options)
        {
            WarpAccount account = Warp.EnsureAccount(options.ForceAccount, false);
            if (account == null)
            {
                Console.Error.WriteLine("WARP hesabı yok.");
                return 5;
            }
            List<EndpointProbe> probes = EndpointSelector.TestAll(account,
                File.Exists(Paths.CableExePath) ? Paths.CableExePath : SystemAccess.FindCableSource(), 10, false);
            if (options.Json)
            {
                var list = new List<object>();
                foreach (EndpointProbe probe in probes)
                {
                    var entry = new JsonObject();
                    entry["address"] = probe.Address;
                    entry["port"] = probe.Port;
                    entry["ok"] = probe.Ok;
                    entry["ms"] = probe.Ms;
                    entry["detail"] = probe.Detail;
                    list.Add(entry);
                }
                Console.WriteLine(Json.Serialize(list, true));
            }
            else
            {
                foreach (EndpointProbe probe in probes)
                    Console.WriteLine((probe.Ok ? "[ OK ] " : "[ -- ] ") + probe.Address + ":" + probe.Port +
                                      "  " + (probe.Ok ? probe.Ms + " ms" : probe.Detail));
            }
            return 0;
        }

        public static int Guard(CliOptions options)
        {
            bool alive = ControlClient.Discover() != null;
            if (!alive)
            {
                Log.Init(Paths.GuardLogPath, "NestOfNET guard", false);
                Log.Warn("Motor yanıt vermiyor; servis yeniden başlatılıyor");
                if (SystemAccess.ServiceExists())
                {
                    SystemAccess.StartService();
                    return 0;
                }
                if (!SystemAccess.TaskExists(AppInfo.TaskHost))
                {
                    Log.Warn("NestOfNETHost görevi yok; kurulum gerekli");
                    return 9;
                }
                SystemAccess.RunTask(AppInfo.TaskHost);
            }
            return 0;
        }

        public static int InstallService(CliOptions options)
        {
            SystemAccess.EnsureDataDirectory();
            StopRunningHost();
            SystemAccess.StopService();
            string detail;
            if (!SystemAccess.EnsureCable(out detail))
            {
                Console.Error.WriteLine("Cable Engine hazırlanamadı: " + detail);
                return 5;
            }
            CopyEngineToDataDir();
            StopRunningHost();
            bool ok = SystemAccess.InstallService() && SystemAccess.StartService();
            SystemAccess.DeleteTask(AppInfo.TaskHost);
            SystemAccess.DeleteTask(AppInfo.TaskGuard);
            EngineSettings settings = EngineSettings.Load();
            settings.Installed = true;
            if (settings.InstalledAt == 0) settings.InstalledAt = Util.UnixNow();
            settings.Save();
            if (options.Json)
                Console.WriteLine(Json.Serialize(new JsonObject().Add("ok", ok).Add("service", AppInfo.ServiceName), true));
            else
                Console.WriteLine(ok ? "NestOfNET servisi kuruldu ve başlatıldı." : "Servis kurulamadı.");
            return ok ? 0 : 3;
        }

        public static int UninstallService(CliOptions options)
        {
            bool ok = SystemAccess.DeleteService();
            SystemAccess.DeleteTask(AppInfo.TaskHost);
            SystemAccess.DeleteTask(AppInfo.TaskGuard);
            if (options.Json) Console.WriteLine(Json.Serialize(new JsonObject().Add("ok", ok), true));
            else Console.WriteLine(ok ? "NestOfNET servisi kaldırıldı." : "Servis kaldırılamadı.");
            return ok ? 0 : 3;
        }

        public static int ServiceStatus(CliOptions options)
        {
            bool exists = SystemAccess.ServiceExists();
            bool running = SystemAccess.ServiceRunning();
            if (options.Json)
            {
                Console.WriteLine(Json.Serialize(new JsonObject()
                    .Add("name", AppInfo.ServiceName)
                    .Add("installed", exists)
                    .Add("running", running), true));
            }
            else
            {
                Console.WriteLine("Servis    : " + AppInfo.ServiceName);
                Console.WriteLine("Kurulu    : " + (exists ? "evet" : "hayır"));
                Console.WriteLine("Çalışıyor : " + (running ? "evet" : "hayır"));
            }
            return 0;
        }

        public static int LeakArm(CliOptions options)
        {
            string detail;
            bool ok = LeakGuard.Arm(ScopeConfig.Load(), out detail);
            if (options.Json) Console.WriteLine(Json.Serialize(new JsonObject().Add("ok", ok).Add("detail", detail).Add("leakGuard", LeakGuard.Status()), true));
            else Console.WriteLine(ok ? "Kill switch etkin: " + detail : "Kill switch kurulamadı: " + detail);
            return ok ? 0 : 7;
        }

        public static int LeakDisarm(CliOptions options)
        {
            string detail;
            bool ok = LeakGuard.Disarm(out detail);
            if (options.Json) Console.WriteLine(Json.Serialize(new JsonObject().Add("ok", ok).Add("detail", detail), true));
            else Console.WriteLine(ok ? "Kill switch kapatıldı." : "Kill switch kapatılamadı: " + detail);
            return ok ? 0 : 7;
        }

        public static int LeakStatus(CliOptions options)
        {
            JsonObject status = LeakGuard.Status();
            if (options.Json) Console.WriteLine(Json.Serialize(status, true));
            else
            {
                Console.WriteLine("Kill switch: " + (status.GetBool("armed", false) ? "ETKİN" : "kapalı"));
                Console.WriteLine("Kural      : " + status.GetInt("rules", 0));
            }
            return 0;
        }

        public static int Host(CliOptions options)
        {
            if (!Native.IsAdmin())
            {
                Console.Error.WriteLine("Motor yönetici hakkı gerektirir.");
                return 3;
            }
            return Supervisor.Instance.RunHost(options.Boot);
        }

        public static int Frag(CliOptions options)
        {
            if (options.Port <= 0)
            {
                Console.Error.WriteLine("--port gerekli");
                return 2;
            }
            FragProxy.Run(options.Port, options.LogPath, options.FragMode, options.Delay);
            return 0;
        }
    }
}

