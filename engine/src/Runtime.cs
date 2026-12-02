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
                    try { Console.WriteLine("NEST " + line); } catch { }
                }
            }
        }
    }

    internal sealed class EngineSettings
    {
        public string Mode = "auto";
        public bool AutoConnect = true;
        public bool AutoFallback = true;
        public bool KillSwitch = true;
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
                settings.KillSwitch = json.GetBool("killSwitch", true);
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
            json["killSwitch"] = KillSwitch;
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

    /// <summary>
    /// Endpoint selection now runs inside Cable Engine (`--probe --json`): a handshake plus a
    /// DNS query through the tunnel, no process per candidate and no sing-box probe config.
    /// </summary>
    internal static class EndpointSelector
    {
        public static EndpointSelection Select(WarpAccount account, string unusedPath, int maxCandidates, int budgetSeconds)
        {
            var selection = new EndpointSelection();
            if (account == null || !account.IsComplete)
            {
                selection.Error = "WARP hesabı yok";
                return selection;
            }
            Log.Step("WARP uçları deneniyor (Cable Engine)");
            List<EndpointProbe> probes = ProbeAll(maxCandidates, budgetSeconds);
            EndpointCache.Record(NetworkInfo.Ssid(), probes);
            foreach (EndpointProbe probe in probes)
            {
                if (!probe.Ok) continue;
                if (selection.Probe == null || probe.Ms < selection.Probe.Ms) selection.Probe = probe;
            }
            if (selection.Probe == null) selection.Error = "çalışan WARP ucu bulunamadı";
            else Log.Ok(selection.Probe.Address + ":" + selection.Probe.Port + " -> " + selection.Probe.Ms + " ms");
            return selection;
        }

        public static List<EndpointProbe> TestAll(WarpAccount account, string unusedPath, int maxCandidates, bool quick)
        {
            List<EndpointProbe> probes = ProbeAll(maxCandidates, quick ? 6 : 12);
            EndpointCache.Record(NetworkInfo.Ssid(), probes);
            return probes;
        }

        private static List<EndpointProbe> ProbeAll(int maxCandidates, int timeoutSeconds)
        {
            var results = new List<EndpointProbe>();
            if (!File.Exists(Paths.AccountPath)) return results;
            List<CableClient.ProbeResult> raw = CableClient.Probe(Paths.CableExePath, Paths.AccountPath, maxCandidates, timeoutSeconds);
            foreach (CableClient.ProbeResult item in raw)
            {
                var probe = new EndpointProbe();
                probe.Address = item.Address;
                probe.Port = item.Port;
                probe.Ok = item.Ok;
                probe.Ms = item.Ok ? (item.HandshakeMs > 0 ? item.HandshakeMs : 0) + (item.DnsMs > 0 ? item.DnsMs : 0) : -1;
                probe.Kind = item.Ok ? "ok" : "http";
                probe.Detail = item.Ok ? ("TLS + DNS OK · " + item.Answer) : item.Error;
                results.Add(probe);
            }
            return results;
        }
    }

    internal sealed class TunnelRuntime
    {
        public string EffectiveMode = "";
        public EndpointCandidate Endpoint;
        public WarpAccount Account;
        public ScopeConfig Scope;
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
        public CableClient Client;
        public CableStatus Status;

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
            SystemAccess.KillStaleCable();
            Scope = scope;
            Scope.Validate();

            Progress.Stage("hazırlık", "Cable Engine hazırlanıyor");
            string detail;
            if (!SystemAccess.EnsureCable(out detail))
            {
                LastError = detail;
                return false;
            }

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

            bool autoRequested = mode == "auto";
            if (autoRequested)
            {
                string blockedDetail;
                if (EndpointCache.WarpKnownBlocked(NetworkInfo.Ssid(), out blockedDetail))
                {
                    Log.Warn(blockedDetail + "; doğrudan DPI'ya geçiliyor");
                    mode = "dpi";
                }
            }

            WarpAccount account = null;
            EndpointProbe chosen = null;
            if (mode == "warp" || mode == "auto")
            {
                Progress.Stage("hesap", "WARP hesabı hazırlanıyor");
                account = Warp.EnsureAccount(false, false);
                if (account != null)
                {
                    Progress.Stage("uç", "Uçlar Cable Engine ile sınanıyor");
                    bool autoProbe = mode == "auto";
                    EndpointSelection selection = EndpointSelector.Select(account, Paths.CableExePath,
                        autoProbe ? 1 : 4, autoProbe ? 6 : 20);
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
            FragPort = 0;
            DiagPort = 0;
            ClashPort = 0;
            ClashSecret = "";

            Progress.Stage("kapsam", "Kapsam dosyası yazılıyor");
            try { Scope.Save(); } catch { }

            int port = Network.FreeTcpPort(AppInfo.ClashPort);
            string token = X25519.RandomHex(16);
            var client = new CableClient(port, token);
            Progress.Stage("başlatma", mode == "warp" ? "WARP tüneli açılıyor" : "DPI tüneli açılıyor");
            string error;
            if (!client.Start(Paths.CableExePath, Paths.AccountPath, Paths.ScopePath, null, null, out error))
            {
                client.Dispose();
                AbortStart(settings, pausedHere, "Cable Engine başlatılamadı: " + error);
                return false;
            }
            if (!client.Connect(mode, out error))
            {
                client.Dispose();
                AbortStart(settings, pausedHere, "Tünel açılamadı: " + error);
                return false;
            }

            Client = client;
            Running = true;
            StartedAt = DateTime.Now;

            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 12000)
            {
                Status = client.TryStatus();
                if (Status != null && Status.Running) break;
                Thread.Sleep(250);
            }
            if (Status == null || !Status.Running)
            {
                LastError = "tünel durumu alınamadı";
                Stop(false, settings);
                AbortStart(settings, pausedHere, LastError);
                return false;
            }

            Progress.Stage("sağlık", "Tünel sağlığı ölçülüyor");
            var healthWatch = Stopwatch.StartNew();
            while (healthWatch.ElapsedMilliseconds < 8000)
            {
                Status = client.TryStatus() ?? Status;
                if (Status.LatencyMs > 0) break;
                Thread.Sleep(500);
            }
            LatencyMs = Status.LatencyMs;
            Healthy = LatencyMs > 0;
            LastHealthDetail = Healthy ? ("HTTP OK · " + LatencyMs + " ms") : "gecikme ölçülemedi";
            if (Healthy) Log.Ok("Tünel hazır · " + (mode == "warp" ? "WARP" : "DPI") + " · " + LatencyMs + " ms");
            else Log.Warn("Tünel kuruldu fakat trafik doğrulanamadı: " + LastHealthDetail);

            WriteRuntimeState();
            return true;
        }

        private void AbortStart(EngineSettings settings, bool pausedHere, string error)
        {
            LastError = error;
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

        public int ProbeHealth(out string detail)
        {
            detail = "";
            if (!Running) { detail = "tünel kapalı"; return -1; }
            CableClient client = Client;
            if (client == null) { detail = "motor yok"; return -1; }
            CableStatus status = client.TryStatus();
            if (status == null) { detail = "motor yanıt vermiyor"; return -1; }
            Status = status;
            if (status.LatencyMs > 0) { detail = "HTTP OK · " + status.LatencyMs + " ms"; return status.LatencyMs; }
            detail = string.IsNullOrEmpty(status.Error) ? "gecikme yok" : status.Error;
            return -1;
        }

        public bool ProcessesAlive()
        {
            CableClient client = Client;
            if (client == null || !client.Started) return false;
            CableStatus status = client.TryStatus();
            if (status == null) return false;
            Status = status;
            return status.Running;
        }

        public void EnsureFrag()
        {
            // The fragmenter lives inside Cable Engine; nothing to supervise here.
        }

        public void RestartSingBox()
        {
            CableClient client = Client;
            if (client == null) return;
            Log.Warn("Cable Engine yeniden başlatılıyor");
            client.Stop();
            string error;
            if (!client.Start(Paths.CableExePath, Paths.AccountPath, Paths.ScopePath, null, null, out error))
            {
                LastError = "yeniden başlatma hatası: " + error;
                return;
            }
            if (!client.Connect(EffectiveMode, out error))
            {
                LastError = "yeniden bağlanma hatası: " + error;
                return;
            }
            Running = true;
            StartedAt = DateTime.Now;
            Healthy = false;
            LatencyMs = -1;
        }

        public void Stop(bool restoreOldApps, EngineSettings settings)
        {
            CableClient client = Client;
            Client = null;
            Status = null;
            if (client != null)
            {
                try { client.Stop(); } catch { }
                try { client.Dispose(); } catch { }
            }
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

        public void WriteRuntimeState()
        {
            var json = new JsonObject();
            json["running"] = Running;
            json["mode"] = EffectiveMode;
            json["endpoint"] = Endpoint == null ? null : new JsonObject()
                .Add("address", Endpoint.Address).Add("port", Endpoint.Port);
            json["latencyMs"] = LatencyMs;
            json["healthy"] = Healthy;
            json["startedAt"] = StartedAt == DateTime.MinValue ? "" : StartedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            json["lastError"] = LastError;
            try { Json.WriteFile(Paths.StatePath, json); } catch { }
        }
    }
}
