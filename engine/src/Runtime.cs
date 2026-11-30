using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace NestOfNET.Engine
{
    internal static class Progress
    {
        private static readonly object Gate = new object();
        public static bool ConsoleEnabled = true;

        public static void Reset()
        {
            foreach (string path in new string[] { Paths.ProgressPath, Paths.DataProgressPath })
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, "", new UTF8Encoding(false));
                }
                catch { }
            }
        }

        public static void Stage(string stage, string message)
        {
            Write("stage", stage, message, false);
            Log.Info(message);
        }

        public static void Result(bool ok, string message)
        {
            Write("result", ok ? "ok" : "error", message, ok);
        }

        private static void Write(string type, string stage, string message, bool final)
        {
            var json = new JsonObject();
            json["type"] = type;
            json["stage"] = stage;
            json["message"] = message;
            json["time"] = Util.IsoNow();
            json["final"] = final;
            string line = Json.Serialize(json, false);
            lock (Gate)
            {
                foreach (string path in new string[] { Paths.ProgressPath, Paths.DataProgressPath })
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.AppendAllText(path, line + "\n", new UTF8Encoding(false));
                    }
                    catch { }
                }
                if (ConsoleEnabled)
                {
                    try { Console.WriteLine("NEST " + line); }
                    catch { }
                }
            }
        }
    }

    internal sealed class EngineSettings
    {
        public string Mode = "auto";
        public bool AutoConnect = true;
        public bool AutoFallback = true;
        public bool Installed;
        public string LastMode = "";
        public long InstalledAt;
        public string FragMode = "tlsrec";
        public int FragDelay = 3;
        public List<PausedApp> PausedApps = new List<PausedApp>();

        public static EngineSettings Load()
        {
            JsonObject json = Json.ReadFile(Paths.EngineSettingsPath);
            var settings = new EngineSettings();
            if (json != null)
            {
                settings.Mode = json.GetString("mode", "auto");
                settings.AutoConnect = json.GetBool("autoConnect", true);
                settings.AutoFallback = json.GetBool("autoFallback", true);
                settings.Installed = json.GetBool("installed", false);
                settings.LastMode = json.GetString("lastMode", "");
                settings.InstalledAt = json.GetLong("installedAt", 0);
                settings.FragMode = json.GetString("fragMode", "tlsrec");
                settings.FragDelay = json.GetInt("fragDelay", 3);
                foreach (object item in json.GetArray("pausedApps"))
                {
                    PausedApp paused = PausedApp.FromJson(item as JsonObject);
                    if (paused != null) settings.PausedApps.Add(paused);
                }
            }
            return settings;
        }

        public void Save()
        {
            var json = new JsonObject();
            json["mode"] = Mode;
            json["autoConnect"] = AutoConnect;
            json["autoFallback"] = AutoFallback;
            json["installed"] = Installed;
            json["lastMode"] = LastMode;
            json["installedAt"] = InstalledAt;
            json["fragMode"] = FragMode;
            json["fragDelay"] = FragDelay;
            var paused = new List<object>();
            foreach (PausedApp app in PausedApps) paused.Add(app.ToJson());
            json["pausedApps"] = paused;
            try { Json.WriteFile(Paths.EngineSettingsPath, json); } catch { }
        }
    }

    internal sealed class EndpointSelection
    {
        public EndpointProbe Probe;
        public string Error = "";
        public bool Ok { get { return Probe != null && Probe.Ok; } }
    }

    internal static class EndpointSelector
    {
        public static EndpointSelection Select(WarpAccount account, string singBoxPath, int maxCandidates, int budgetSeconds)
        {
            var selection = new EndpointSelection();
            if (account == null || !account.IsComplete)
            {
                selection.Error = "WARP hesabı yok";
                return selection;
            }
            List<EndpointCandidate> candidates = Warp.Candidates(account, maxCandidates);
            if (candidates.Count == 0)
            {
                selection.Error = "uç adayı yok";
                return selection;
            }

            Log.Step("WARP uçları deneniyor (" + candidates.Count + " aday)");
            var watch = Stopwatch.StartNew();
            int successes = 0;
            foreach (EndpointCandidate candidate in candidates)
            {
                if (watch.Elapsed.TotalSeconds > budgetSeconds)
                {
                    Log.Warn("Uç süresi doldu, kalan adaylar atlandı");
                    break;
                }
                Log.Info("uç deneniyor: " + candidate.Address + ":" + candidate.Port);
                EndpointProbe probe = Probe(account, candidate, singBoxPath, 1, 5);
                if (probe.Ok)
                {
                    Log.Ok(probe.Address + ":" + probe.Port + " -> " + probe.Ms + " ms");
                    successes++;
                    if (selection.Probe == null || probe.Ms < selection.Probe.Ms) selection.Probe = probe;
                    if (selection.Probe.Ms <= 1200 || successes >= 3) break;
                }
                else
                {
                    Log.Warn(probe.Address + ":" + probe.Port + " -> yok (" + probe.Detail + ")");
                }
            }
            if (selection.Probe == null) selection.Error = "çalışan WARP ucu bulunamadı";
            return selection;
        }

        public static List<EndpointProbe> TestAll(WarpAccount account, string singBoxPath, int maxCandidates, bool quick)
        {
            var results = new List<EndpointProbe>();
            if (account == null || !account.IsComplete) return results;
            foreach (EndpointCandidate candidate in Warp.Candidates(account, maxCandidates))
            {
                results.Add(Probe(account, candidate, singBoxPath, 1, quick ? 4 : 5));
            }
            return results;
        }

        private static EndpointProbe Probe(WarpAccount account, EndpointCandidate candidate, string singBoxPath, int attempts, int timeoutSec)
        {
            var probe = new EndpointProbe { Address = candidate.Address, Port = candidate.Port, Label = candidate.Label };
            if (attempts < 1) attempts = 1;

            for (int attempt = 0; attempt < attempts; attempt++)
            {
                int listenPort = Network.FreeTcpPort(0);
                string workDir = Path.Combine(Path.GetTempPath(), "nest-probe-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(workDir);
                string configPath = Path.Combine(workDir, "probe.json");
                string logPath = Path.Combine(workDir, "probe.log");
                Process process = null;
                try
                {
                    JsonObject config = ConfigBuilder.Probe(account, candidate, listenPort, logPath);
                    if (!ConfigBuilder.Write(configPath, config)) { probe.Detail = "config"; continue; }
                    Log.Info("probe: sing-box başlatılıyor " + candidate.Address + ":" + candidate.Port + " port " + listenPort);
                    process = Shell.StartHidden(singBoxPath, "run -c " + Shell.Quote(configPath));
                    if (!Network.WaitForTcp("127.0.0.1", listenPort, 6000))
                    {
                        Log.Warn("probe: mixed inbound açılmadı");
                        probe.Detail = "sing-box başlamadı";
                        continue;
                    }
                    Log.Info("probe: bağlantı denenecek");
                    WebResult web = Web.GetViaProxyBounded("https://discord.com/api/v9/gateway", listenPort, timeoutSec);
                    Log.Info("probe: sonuç ok=" + web.Ok + " ms=" + web.Ms + " hata=" + web.Error);
                    probe.Ok = web.Ok && web.Body.IndexOf("gateway", StringComparison.OrdinalIgnoreCase) >= 0;
                    probe.Ms = (int)web.Ms;
                    probe.Detail = probe.Ok ? "TLS + HTTP OK" : (string.IsNullOrEmpty(web.Error) ? "yanıt beklenmedik" : web.Error);
                    probe.Kind = probe.Ok ? "ok" : "http";
                    if (probe.Ok) return probe;
                }
                catch (Exception ex)
                {
                    probe.Detail = ex.Message;
                }
                finally
                {
                    if (process != null && !process.HasExited)
                    {
                        try { process.Kill(); process.WaitForExit(2000); } catch { }
                    }
                    try { if (Directory.Exists(workDir)) Directory.Delete(workDir, true); } catch { }
                }
                Thread.Sleep(150);
            }
            return probe;
        }
    }

    internal sealed class TunnelRuntime
    {
        public string EffectiveMode = "";
        public EndpointCandidate Endpoint;
        public WarpAccount Account;
        public ScopeConfig Scope;
        public Process SingBox;
        public Process Frag;
        public int FragPort;
        public int DiagPort;
        public int ClashPort;
        public string ClashSecret = "";
        public DateTime StartedAt;
        public bool Running;
        public bool Healthy;
        public volatile bool Busy;
        public int LatencyMs = -1;
        public string LastError = "";
        public string LastHealthDetail = "";
        public string ConfigPath = "";

        public bool IsWarp { get { return EffectiveMode == "warp"; } }
        public long UptimeSeconds
        {
            get { return Running && StartedAt != DateTime.MinValue ? (long)(DateTime.Now - StartedAt).TotalSeconds : 0; }
        }

        public bool Start(ScopeConfig scope, string requestedMode, string endpointOverride, bool pauseOldApps, EngineSettings settings)
        {
            Busy = true;
            try
            {
                return StartCore(scope, requestedMode, endpointOverride, pauseOldApps, settings);
            }
            finally
            {
                Busy = false;
            }
        }

        private bool StartCore(ScopeConfig scope, string requestedMode, string endpointOverride, bool pauseOldApps, EngineSettings settings)
        {
            Stop(false, settings);
            Scope = scope;
            Scope.Validate();
            Progress.Stage("hazırlık", "Motor ikilileri denetleniyor");
            string detail;
            if (!SystemAccess.EnsureBinaries(true, out detail))
            {
                LastError = detail;
                return false;
            }
            string singBox = Paths.SingBoxPath;

            // Nothing else may hold an auto-route TUN while we probe WARP endpoints:
            // WarpCord/NetCord would capture our probe traffic and make a good endpoint
            // look dead. Pause them before any network probe; restore if we fail.
            bool pausedHere = false;
            bool hadPaused = settings.PausedApps != null && settings.PausedApps.Count > 0;
            bool oldAppsRunning = SystemAccess.OldAppsRunning();
            if (pauseOldApps && (!hadPaused || oldAppsRunning))
            {
                List<string> notes;
                settings.PausedApps = SystemAccess.PauseOldApps(out notes);
                settings.Save();
                pausedHere = settings.PausedApps.Count > 0;
            }

            string mode = scope.Mode;
            if (!string.IsNullOrEmpty(requestedMode) && requestedMode != "auto") mode = requestedMode;
            if (mode != "warp" && mode != "dpi" && mode != "auto") mode = "auto";

            WarpAccount account = null;
            EndpointProbe chosen = null;
            if (mode == "warp" || mode == "auto")
            {
                Progress.Stage("hesap", "WARP hesabı hazırlanıyor");
                account = Warp.EnsureAccount(false, false);
                if (account != null)
                {
                    EndpointCandidate forced = ParseEndpoint(endpointOverride);
                    if (forced != null)
                    {
                        EndpointProbe probe = EndpointSelector.TestAll(account, singBox, 12, false).Find(
                            delegate(EndpointProbe p) { return p.Address == forced.Address && p.Port == forced.Port; });
                        if (probe != null && probe.Ok)
                        {
                            chosen = probe;
                            mode = "warp";
                        }
                        else
                        {
                            Log.Warn("Sabitlenen uç yanıt vermedi, otomatik seçime dönülüyor");
                        }
                    }
                    if (chosen == null)
                    {
                        Progress.Stage("uç", "Uçlar sınanıyor");
                        EndpointSelection selection = EndpointSelector.Select(account, singBox, 2, 15);
                        if (selection.Ok)
                        {
                            chosen = selection.Probe;
                            mode = "warp";
                        }
                        else if (mode == "warp")
                        {
                            AbortStart(settings, pausedHere, "WARP ucu bulunamadı: " + selection.Error);
                            return false;
                        }
                        else
                        {
                            Log.Warn("WARP çalışmıyor; DPI motoruna geçiliyor");
                            mode = "dpi";
                        }
                    }
                }
                else if (mode == "warp")
                {
                    AbortStart(settings, pausedHere, "WARP hesabı oluşturulamadı");
                    return false;
                }
                else
                {
                    mode = "dpi";
                }
            }

            EffectiveMode = mode;
            Account = account;
            Endpoint = chosen == null ? null : new EndpointCandidate
            {
                Address = chosen.Address,
                Port = chosen.Port,
                Label = chosen.Label
            };
            FragPort = Network.FreeTcpPort(AppInfo.FragPort);
            DiagPort = Network.FreeTcpPort(0);
            ClashPort = Network.FreeTcpPort(AppInfo.ClashPort);
            ClashSecret = X25519.RandomHex(16);

            string configPath = Paths.ConfigPath;
            Progress.Stage("config", "Tünel yapılandırması üretiliyor");
            JsonObject config = ConfigBuilder.Tunnel(Scope, mode, account,
                chosen == null ? null : new EndpointCandidate { Address = chosen.Address, Port = chosen.Port, Label = chosen.Label },
                FragPort, ClashPort, ClashSecret, Paths.TunnelLogPath);
            ConfigBuilder.AddDiagnosticInbound(config, DiagPort, mode == "warp");
            if (!ConfigBuilder.Write(configPath, config))
            {
                AbortStart(settings, pausedHere, "config yazılamadı");
                return false;
            }
            SystemAccess.ProtectSecret(configPath);
            ConfigPath = configPath;

            Progress.Stage("doğrulama", "sing-box yapılandırmayı denetliyor");
            string output;
            if (!ConfigBuilder.Check(singBox, configPath, out output))
            {
                AbortStart(settings, pausedHere, "Config geçersiz: " + output);
                return false;
            }

            Progress.Stage("başlatma", mode == "warp" ? "WARP tüneli açılıyor" : "DPI tüneli açılıyor");
            if (mode != "warp")
            {
                if (!StartFrag())
                {
                    AbortStart(settings, pausedHere, "Parçalayıcı başlatılamadı");
                    return false;
                }
            }

            if (!StartSingBox())
            {
                StopProcesses();
                AbortStart(settings, pausedHere, "sing-box başlatılamadı");
                return false;
            }

            if (!Network.WaitForTun(AppInfo.TunName, 30000))
            {
                StopProcesses();
                AbortStart(settings, pausedHere, "NestOfNET TUN adaptörü açılmadı");
                return false;
            }
            if (!Network.WaitForTcp("127.0.0.1", ClashPort, 12000))
            {
                Log.Warn("Clash API geç açıldı; trafik sayaçları biraz sonra gelir");
            }

            Running = true;
            StartedAt = DateTime.Now;
            Progress.Stage("sağlık", "Tünel sağlığı ölçülüyor");
            bool healthy = false;
            string healthDetail = "";
            for (int i = 0; i < 4; i++)
            {
                int ms = ProbeHealth(out healthDetail);
                if (ms > 0) { healthy = true; LatencyMs = ms; break; }
                Thread.Sleep(900);
            }
            Healthy = healthy;
            LastHealthDetail = healthDetail;
            if (!healthy)
            {
                LastError = "Tünel kuruldu fakat trafik doğrulanamadı: " + healthDetail;
                Log.Warn(LastError);
            }
            else
            {
                Log.Ok("Tünel hazır · " + (mode == "warp" ? "WARP" : "DPI") + " · " + LatencyMs + " ms");
            }
            WriteRuntimeState();
            return true;
        }

        private void AbortStart(EngineSettings settings, bool pausedHere, string error)
        {
            LastError = error;
            try { StopProcesses(); } catch { }
            if (!pausedHere || settings == null) return;
            try
            {
                List<string> notes;
                SystemAccess.RestoreOldApps(settings.PausedApps, out notes);
                settings.PausedApps = new List<PausedApp>();
                settings.Save();
            }
            catch { }
        }

        private EndpointCandidate ParseEndpoint(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            int colon = value.LastIndexOf(':');
            if (colon <= 0) return null;
            int port;
            if (!int.TryParse(value.Substring(colon + 1), out port)) return null;
            string address = value.Substring(0, colon).Trim('[', ']');
            if (string.IsNullOrEmpty(address)) return null;
            return new EndpointCandidate { Address = address, Port = port, Label = "manual" };
        }

        private bool StartFrag()
        {
            try
            {
                string engine = SystemAccess.EnginePath();
                string args = "--frag --no-elevate --port " + FragPort.ToString(CultureInfo.InvariantCulture) +
                              " --mode tlsrec --delay 3 --log " + Shell.Quote(Paths.FragLogPath);
                Frag = Shell.StartHidden(engine, args);
                if (!Network.WaitForTcp("127.0.0.1", FragPort, 6000))
                {
                    LastError = "Parçalayıcı portu açılmadı";
                    return false;
                }
                Log.Ok("Parçalayıcı 127.0.0.1:" + FragPort);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Parçalayıcı hatası: " + ex.Message);
                return false;
            }
        }

        private bool StartSingBox()
        {
            try
            {
                if (!File.Exists(Paths.SingBoxPath))
                {
                    LastError = "sing-box.exe yok";
                    return false;
                }
                SingBox = Shell.StartHidden(Paths.SingBoxPath, "run -c " + Shell.Quote(ConfigPath));
                Thread.Sleep(300);
                if (SingBox.HasExited)
                {
                    LastError = "sing-box hemen kapandı (kod " + SingBox.ExitCode + ")";
                    return false;
                }
                Log.Ok("sing-box başladı (pid " + SingBox.Id + ")");
                return true;
            }
            catch (Exception ex)
            {
                LastError = "sing-box hatası: " + ex.Message;
                return false;
            }
        }

        /// <summary>0..N ms for a tunneled HTTPS request, -1 when the tunnel is not carrying traffic.</summary>
        public int ProbeHealth(out string detail)
        {
            detail = "";
            if (!Running) { detail = "tünel kapalı"; return -1; }
            try
            {
                int proxyPort = IsWarp ? DiagPort : FragPort;
                WebResult web = Web.GetViaProxyBounded("https://discord.com/api/v9/gateway", proxyPort, 9);
                if (web.Ok && web.Body.IndexOf("gateway", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    detail = "HTTP " + web.Status;
                    return (int)web.Ms;
                }
                detail = string.IsNullOrEmpty(web.Error) ? "yanıt beklenmedik" : web.Error;
                LastHealthDetail = detail;
                return -1;
            }
            catch (Exception ex)
            {
                detail = ex.Message;
                return -1;
            }
        }

        public bool ProcessesAlive()
        {
            bool singBoxAlive = SingBox != null && !SingBox.HasExited;
            bool fragAlive = IsWarp || (Frag != null && !Frag.HasExited);
            return singBoxAlive && fragAlive;
        }

        public void EnsureFrag()
        {
            if (IsWarp) return;
            if (Frag != null && !Frag.HasExited) return;
            Log.Warn("Parçalayıcı düştü, yeniden başlatılıyor");
            StartFrag();
        }

        public void RestartSingBox()
        {
            try
            {
                if (SingBox != null && !SingBox.HasExited) { SingBox.Kill(); SingBox.WaitForExit(3000); }
            }
            catch { }
            if (File.Exists(ConfigPath)) StartSingBox();
        }

        public void Stop(bool restoreOldApps, EngineSettings settings)
        {
            StopProcesses();
            Running = false;
            Healthy = false;
            StartedAt = DateTime.MinValue;
            LatencyMs = -1;
            LastError = "";
            LastHealthDetail = "";
            if (restoreOldApps && settings != null)
            {
                List<string> notes;
                SystemAccess.RestoreOldApps(settings.PausedApps, out notes);
                settings.PausedApps = new List<PausedApp>();
                settings.Save();
            }
        }

        private void StopProcesses()
        {
            try
            {
                if (SingBox != null && !SingBox.HasExited) { SingBox.Kill(); SingBox.WaitForExit(5000); }
            }
            catch { }
            try
            {
                if (Frag != null && !Frag.HasExited) { Frag.Kill(); Frag.WaitForExit(3000); }
            }
            catch { }
            SingBox = null;
            Frag = null;

            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 6000 && Network.TunPresent(AppInfo.TunName))
                Thread.Sleep(200);
        }

        public void WriteRuntimeState()
        {
            var json = new JsonObject();
            json["running"] = Running;
            json["mode"] = EffectiveMode;
            json["endpoint"] = Endpoint == null ? null : new JsonObject()
                .Add("address", Endpoint.Address).Add("port", Endpoint.Port);
            json["fragPort"] = FragPort;
            json["diagPort"] = DiagPort;
            json["startedAt"] = StartedAt == DateTime.MinValue ? "" : StartedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            json["healthy"] = Healthy;
            json["latencyMs"] = LatencyMs;
            json["lastError"] = LastError;
            try { Json.WriteFile(Paths.StatePath, json); } catch { }
        }
    }
}
