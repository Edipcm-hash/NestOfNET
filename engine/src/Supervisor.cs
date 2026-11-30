using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace NestOfNET.Engine
{
    internal sealed class TrafficSample
    {
        public long T;
        public long Down;
        public long Up;

        public JsonObject ToJson()
        {
            var json = new JsonObject();
            json["t"] = T;
            json["down"] = Down;
            json["up"] = Up;
            return json;
        }
    }

    internal sealed class EventRecord
    {
        public int Seq;
        public string Time = "";
        public string Kind = "";
        public string Text = "";

        public JsonObject ToJson()
        {
            var json = new JsonObject();
            json["seq"] = Seq;
            json["time"] = Time;
            json["kind"] = Kind;
            json["text"] = Text;
            return json;
        }
    }

    internal sealed class DailyStats
    {
        public string Date = DateTime.Now.ToString("yyyy-MM-dd");
        public long Rx;
        public long Tx;
        public List<JsonObject> History = new List<JsonObject>();
    }

    internal sealed class Supervisor
    {
        public static readonly Supervisor Instance = new Supervisor();

        private readonly object _sync = new object();
        private readonly object _commandLock = new object();
        private readonly object _eventLock = new object();
        private readonly object _statsLock = new object();

        private EngineSettings _settings;
        private ScopeConfig _scope;
        private TunnelRuntime _runtime;
        private BrowserInfo _browser;
        private ControlServer _server;
        private DateTime _hostStarted = DateTime.Now;
        private int _controlPort;
        private string _token = "";
        private bool _shutdown;
        private bool _desiredRunning;
        private bool _installed;
        private bool _bootMode;
        private volatile bool _commandActive;

        private readonly List<EventRecord> _events = new List<EventRecord>();
        private int _eventSeq;
        private readonly List<int> _latencySamples = new List<int>();
        private readonly List<TrafficSample> _traffic = new List<TrafficSample>();
        private readonly Dictionary<string, long[]> _topApps = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long[]> _connectionsSeen = new Dictionary<string, long[]>(StringComparer.Ordinal);
        private DateTime _connectionPrune = DateTime.Now;

        private long _lastTotalDown;
        private long _lastTotalUp;
        private long _sessionRx;
        private long _sessionTx;
        private long _lastTunRx;
        private long _lastTunTx;
        private long _rateDown;
        private long _rateUp;
        private DateTime _lastTrafficAt = DateTime.MinValue;
        private DateTime _lastStatsSave = DateTime.Now;
        private DateTime _lastIpProbe = DateTime.MinValue;

        private DailyStats _stats = new DailyStats();
        private string _publicIp = "";
        private JsonObject _provider;
        private int _dnsMs = -1;
        private int _internetMs = -1;
        private bool _internetOk;
        private DateTime _lastProbe = DateTime.MinValue;
        private int _healthFailures;
        private DateTime _firstUnhealthy = DateTime.MinValue;
        private DateTime _lastFallback = DateTime.MinValue;
        private DateTime _lastHeal = DateTime.MinValue;
        private int _repairs;
        private string _lastHealStatus = "";
        private DateTime _lastRestart = DateTime.MinValue;
        private int _restarts;
        private DateTime _restartWindowStart = DateTime.Now;
        private static Mutex _hostMutex;

        public string ControlToken { get { return _token; } }
        public int ControlPort { get { return _controlPort; } }
        public EngineSettings Settings { get { return _settings; } }
        public ScopeConfig Scope { get { return _scope; } }
        public TunnelRuntime Runtime { get { return _runtime; } }
        public bool DesiredRunning { get { return _desiredRunning; } }
        public BrowserInfo Browser { get { return _browser; } }

        public void Initialize(bool bootMode)
        {
            Paths.EnsureDirectories();
            SystemAccess.EnsureDataDirectory();
            _bootMode = bootMode;
            _settings = EngineSettings.Load();
            _scope = ScopeConfig.Load();
            _installed = _settings.Installed || (SystemAccess.TaskExists(AppInfo.TaskHost) && File.Exists(Paths.SingBoxPath));
            _runtime = new TunnelRuntime();
            _token = X25519.RandomHex(16);
            _desiredRunning = false;
            LoadEvents();
            LoadStats();
            DetectBrowser();
            WriteControlToken();
            if (!_settings.AutoConnect && _settings.PausedApps != null && _settings.PausedApps.Count > 0)
            {
                List<string> notes;
                SystemAccess.RestoreOldApps(_settings.PausedApps, out notes);
                _settings.PausedApps = new List<PausedApp>();
                _settings.Save();
                AddEvent("disconnect", "Önceki oturumdan kalan uygulama görevleri geri açıldı");
            }
            Log.Init(Paths.HostLogPath, "NestOfNET host", true);
            // Do not mirror every warning into the UI timeline: endpoint probe
            // failures are diagnostic noise. Only explicit events are surfaced.
        }

        private void WriteControlToken()
        {
            try
            {
                File.WriteAllText(Paths.TokenPath, _token, new System.Text.UTF8Encoding(false));
                SystemAccess.AllowUsersRead(Paths.TokenPath);
            }
            catch { }
        }

        private void DetectBrowser()
        {
            try
            {
                _browser = BrowserDetector.Detect("", false);
                if (_browser != null && _browser.Ok)
                {
                    _scope.ApplyBrowser(_browser);
                    _scope.Save();
                    Log.Info("Varsayılan tarayıcı: " + _browser.Name + " (" + _browser.Exe + ")");
                }
                else
                {
                    Log.Warn("Tarayıcı tespit edilemedi: " + (_browser == null ? "" : _browser.Detail));
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Tarayıcı tespiti hatası: " + ex.Message);
            }
        }

        // ------------------------------------------------------------- events --
        private void LoadEvents()
        {
            try
            {
                if (!File.Exists(Paths.EventsPath)) return;
                string[] lines = File.ReadAllLines(Paths.EventsPath);
                int start = Math.Max(0, lines.Length - 200);
                for (int i = start; i < lines.Length; i++)
                {
                    JsonObject json = Json.TryParseObject(lines[i]);
                    if (json == null) continue;
                    var record = new EventRecord();
                    record.Seq = json.GetInt("seq", 0);
                    record.Time = json.GetString("time", "");
                    record.Kind = json.GetString("kind", "");
                    record.Text = json.GetString("text", "");
                    if (string.Equals(record.Kind, "log", StringComparison.OrdinalIgnoreCase)) continue;
                    if (record.Seq > _eventSeq) _eventSeq = record.Seq;
                    _events.Add(record);
                }
            }
            catch { }
        }

        public void AddEvent(string kind, string text)
        {
            lock (_eventLock)
            {
                _eventSeq++;
                var record = new EventRecord
                {
                    Seq = _eventSeq,
                    Time = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                    Kind = kind,
                    Text = text
                };
                _events.Add(record);
                if (_events.Count > 250) _events.RemoveRange(0, _events.Count - 250);
                try
                {
                    File.AppendAllText(Paths.EventsPath, Json.Serialize(record.ToJson(), false) + "\n",
                        new System.Text.UTF8Encoding(false));
                }
                catch { }
            }
        }

        public JsonObject EventsJson(int after)
        {
            var list = new List<object>();
            lock (_eventLock)
            {
                foreach (EventRecord record in _events)
                {
                    if (record.Seq > after) list.Add(record.ToJson());
                }
            }
            var json = new JsonObject();
            json["events"] = list;
            return json;
        }

        // -------------------------------------------------------------- stats --
        private void LoadStats()
        {
            try
            {
                JsonObject json = Json.ReadFile(Paths.StatsPath);
                if (json == null) return;
                if (string.Equals(json.GetString("date", ""), DateTime.Now.ToString("yyyy-MM-dd"), StringComparison.Ordinal))
                {
                    _stats.Date = json.GetString("date", DateTime.Now.ToString("yyyy-MM-dd"));
                    _stats.Rx = json.GetLong("rx", 0);
                    _stats.Tx = json.GetLong("tx", 0);
                }
                foreach (object item in json.GetArray("history"))
                {
                    JsonObject entry = item as JsonObject;
                    if (entry != null) _stats.History.Add(entry);
                }
            }
            catch { }
        }

        private void SaveStats()
        {
            lock (_statsLock)
            {
                var json = new JsonObject();
                json["date"] = _stats.Date;
                json["rx"] = _stats.Rx;
                json["tx"] = _stats.Tx;
                json["history"] = _stats.History;
                try { Json.WriteFile(Paths.StatsPath, json); } catch { }
            }
        }

        private void RollStatsDate()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (_stats.Date == today || _stats.Date == DateTime.Now.AddDays(-1).ToString("yyyy-MM-dd")) return;
            if (_stats.Rx > 0 || _stats.Tx > 0)
            {
                var entry = new JsonObject();
                entry["date"] = _stats.Date;
                entry["rx"] = _stats.Rx;
                entry["tx"] = _stats.Tx;
                _stats.History.Add(entry);
                if (_stats.History.Count > 30) _stats.History.RemoveAt(0);
            }
            _stats.Date = today;
            _stats.Rx = 0;
            _stats.Tx = 0;
        }

        private void AddTraffic(long down, long up)
        {
            lock (_statsLock)
            {
                RollStatsDate();
                _sessionRx += down;
                _sessionTx += up;
                _stats.Rx += down;
                _stats.Tx += up;
            }
        }

        // ------------------------------------------------------------ traffic --
        private void SampleTraffic()
        {
            if (_runtime == null || !_runtime.Running) { _rateDown = 0; _rateUp = 0; return; }
            long down = 0, up = 0;
            bool fromClash = false;
            try
            {
                Dictionary<string, string> headers = new Dictionary<string, string>();
                if (!string.IsNullOrEmpty(_runtime.ClashSecret))
                    headers["Authorization"] = "Bearer " + _runtime.ClashSecret;
                WebResult result = Web.Get("http://127.0.0.1:" + _runtime.ClashPort + "/connections", 2, headers);
                if (result.Ok)
                {
                    JsonObject json = Json.TryParseObject(result.Body);
                    if (json != null)
                    {
                        long totalDown = json.GetLong("downloadTotal", 0);
                        long totalUp = json.GetLong("uploadTotal", 0);
                        if (_lastTotalDown <= totalDown) down = totalDown - _lastTotalDown;
                        if (_lastTotalUp <= totalUp) up = totalUp - _lastTotalUp;
                        _lastTotalDown = totalDown;
                        _lastTotalUp = totalUp;
                        fromClash = true;
                        TrackConnections(json);
                    }
                }
            }
            catch { }

            if (!fromClash)
            {
                long[] tun = Network.TunBytes(AppInfo.TunName);
                if (_lastTunRx <= tun[0]) down += tun[0] - _lastTunRx;
                if (_lastTunTx <= tun[1]) up += tun[1] - _lastTunTx;
                _lastTunRx = tun[0];
                _lastTunTx = tun[1];
            }

            long seconds = 1;
            if (_lastTrafficAt != DateTime.MinValue)
            {
                seconds = Math.Max(1, (long)(DateTime.Now - _lastTrafficAt).TotalSeconds);
            }
            _lastTrafficAt = DateTime.Now;
            _rateDown = down / seconds;
            _rateUp = up / seconds;
            AddTraffic(down, up);

            var sample = new TrafficSample { T = Util.UnixNow(), Down = _rateDown, Up = _rateUp };
            lock (_sync)
            {
                _traffic.Add(sample);
                while (_traffic.Count > 60) _traffic.RemoveAt(0);
            }

            if ((DateTime.Now - _lastStatsSave).TotalSeconds >= 30)
            {
                SaveStats();
                _lastStatsSave = DateTime.Now;
            }
        }

        private void TrackConnections(JsonObject json)
        {
            try
            {
                List<object> connections = json.GetArray("connections");
                var alive = new HashSet<string>(StringComparer.Ordinal);
                foreach (object item in connections)
                {
                    JsonObject connection = item as JsonObject;
                    if (connection == null) continue;
                    string id = connection.GetString("id", "");
                    if (string.IsNullOrEmpty(id)) continue;
                    alive.Add(id);
                    JsonObject metadata = connection.GetObject("metadata");
                    string path = metadata != null ? metadata.GetString("processPath", "") : "";
                    if (string.IsNullOrEmpty(path)) path = "bilinmiyor";
                    string name = Path.GetFileName(path);
                    if (string.IsNullOrEmpty(name)) name = path;
                    long currentUp = connection.GetLong("upload", 0);
                    long currentDown = connection.GetLong("download", 0);
                    long[] previous;
                    if (_connectionsSeen.TryGetValue(id, out previous))
                    {
                        long deltaDown = Math.Max(0, currentDown - previous[0]);
                        long deltaUp = Math.Max(0, currentUp - previous[1]);
                        if (deltaDown > 0 || deltaUp > 0) AddTopApp(name, deltaDown, deltaUp);
                        previous[0] = currentDown;
                        previous[1] = currentUp;
                    }
                    else
                    {
                        _connectionsSeen[id] = new long[] { currentDown, currentUp };
                    }
                }
                if ((DateTime.Now - _connectionPrune).TotalSeconds > 60)
                {
                    var stale = new List<string>();
                    foreach (string key in _connectionsSeen.Keys) if (!alive.Contains(key)) stale.Add(key);
                    foreach (string key in stale) _connectionsSeen.Remove(key);
                    _connectionPrune = DateTime.Now;
                }
            }
            catch { }
        }

        private void AddTopApp(string name, long down, long up)
        {
            lock (_topApps)
            {
                long[] totals;
                if (!_topApps.TryGetValue(name, out totals)) { totals = new long[2]; _topApps[name] = totals; }
                totals[0] += down;
                totals[1] += up;
            }
        }

        public JsonObject TrafficJson()
        {
            var samples = new List<object>();
            lock (_sync)
            {
                foreach (TrafficSample sample in _traffic) samples.Add(sample.ToJson());
            }
            var json = new JsonObject();
            json["samples"] = samples;
            json["todayRx"] = _stats.Rx;
            json["todayTx"] = _stats.Tx;
            json["sessionRx"] = _sessionRx;
            json["sessionTx"] = _sessionTx;
            json["rxBps"] = _rateDown;
            json["txBps"] = _rateUp;
            return json;
        }

        // ------------------------------------------------------------- probes --
        private void ProbeLoop()
        {
            while (!_shutdown)
            {
                Thread.Sleep(2000);
                if (_shutdown) break;
                if (_runtime != null && _runtime.Running)
                {
                    try
                    {
                        string detail;
                        int ms = _runtime.ProbeHealth(out detail);
                        if (ms > 0)
                        {
                            _runtime.LatencyMs = ms;
                            _runtime.Healthy = true;
                            _healthFailures = 0;
                            _firstUnhealthy = DateTime.MinValue;
                            _internetOk = true;
                            _internetMs = ms;
                            _dnsMs = Math.Max(1, ms / 2);
                            lock (_sync)
                            {
                                _latencySamples.Add(ms);
                                while (_latencySamples.Count > 40) _latencySamples.RemoveAt(0);
                            }
                        }
                        else
                        {
                            _healthFailures++;
                            _runtime.Healthy = false;
                            _internetOk = false;
                            if (_firstUnhealthy == DateTime.MinValue) _firstUnhealthy = DateTime.Now;
                            if (!string.IsNullOrEmpty(detail)) _runtime.LastHealthDetail = detail;
                        }
                        MaybeFallback();
                    }
                    catch { }

                    if ((DateTime.Now - _lastIpProbe).TotalMinutes >= 5 || _lastIpProbe == DateTime.MinValue)
                    {
                        _lastIpProbe = DateTime.Now;
                        RefreshIdentity();
                    }
                }
                else
                {
                    _healthFailures = 0;
                }
            }
        }

        private void RefreshIdentity()
        {
            if (_runtime == null || !_runtime.Running) return;
            try
            {
                int proxyPort = _runtime.IsWarp ? _runtime.DiagPort : _runtime.FragPort;
                JsonObject provider = Web.GetProviderViaProxy(proxyPort, 10);
                if (provider != null)
                {
                    _provider = provider;
                    _publicIp = provider.GetString("ip", _publicIp);
                    if (_runtime.IsWarp && !string.IsNullOrEmpty(_publicIp)) _internetOk = true;
                }
            }
            catch { }
        }

        private void ResetConnectionMetrics()
        {
            _publicIp = "";
            _provider = null;
            _internetOk = false;
            _internetMs = -1;
            _dnsMs = -1;
            _healthFailures = 0;
            _firstUnhealthy = DateTime.MinValue;
            _lastIpProbe = DateTime.MinValue;
            _sessionRx = 0;
            _sessionTx = 0;
            _lastTotalDown = 0;
            _lastTotalUp = 0;
            _lastTunRx = 0;
            _lastTunTx = 0;
            _rateDown = 0;
            _rateUp = 0;
            lock (_topApps) { _topApps.Clear(); }
            _connectionsSeen.Clear();
            lock (_sync) { _latencySamples.Clear(); _traffic.Clear(); }
        }

        private void MaybeFallback()
        {
            if (!_settings.AutoFallback) return;
            if (_scope.Mode != "auto") return;
            if (_runtime == null || !_runtime.IsWarp) return;
            if (_healthFailures < 3) return;
            if (_firstUnhealthy == DateTime.MinValue || (DateTime.Now - _firstUnhealthy).TotalSeconds < 40) return;
            if ((DateTime.Now - _lastFallback).TotalMinutes < 5) return;

            _lastFallback = DateTime.Now;
            Log.Warn("WARP tüneli trafik taşımıyor; DPI motoruna otomatik geçiş");
            AddEvent("mode", "WARP sağlıksız: DPI motoruna geçildi");
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (_commandLock)
                {
                    _commandActive = true;
                    try
                    {
                        _runtime.Stop(false, _settings);
                        bool ok = _runtime.Start(_scope, "dpi", "", false, _settings);
                        _settings.LastMode = _runtime.EffectiveMode;
                        _settings.Save();
                        _desiredRunning = ok;
                        _installed = true;
                        AddEvent("connect", ok ? "DPI tüneli kuruldu" : "DPI geçişi başarısız");
                    }
                    finally
                    {
                        _commandActive = false;
                    }
                }
            });
        }

        // ------------------------------------------------------------ watchdog --
        private void Watchdog()
        {
            if (_commandActive || _runtime == null || !_runtime.Running || _runtime.Busy) return;
            if (!_runtime.ProcessesAlive())
            {
                if ((DateTime.Now - _lastRestart).TotalSeconds < 5) return;
                if ((DateTime.Now - _restartWindowStart).TotalMinutes > 5)
                {
                    _restartWindowStart = DateTime.Now;
                    _restarts = 0;
                }
                if (_restarts >= 5)
                {
                    _runtime.Healthy = false;
                    _runtime.LastError = "Ard arda yeniden başlatma sınırı aşıldı";
                    return;
                }
                _restarts++;
                _lastRestart = DateTime.Now;
                _repairs++;
                _lastHeal = DateTime.Now;
                _lastHealStatus = "repaired";
                Log.Warn("Tünel süreçleri düştü; onarılıyor (#" + _restarts + ")");
                AddEvent("heal", "Tünel süreçleri düştü, yeniden başlatıldı");
                try
                {
                    _runtime.EnsureFrag();
                    _runtime.RestartSingBox();
                }
                catch { }
                return;
            }
            if (!Network.TunPresent(AppInfo.TunName))
            {
                if ((DateTime.Now - _lastRestart).TotalSeconds < 8) return;
                _lastRestart = DateTime.Now;
                _repairs++;
                Log.Warn("TUN adaptörü yok; sing-box yeniden başlatılıyor");
                AddEvent("heal", "TUN adaptörü düştü, yeniden başlatıldı");
                try { _runtime.RestartSingBox(); } catch { }
            }
        }

        // -------------------------------------------------------------- state --
        public JsonObject Snapshot()
        {
            var json = new JsonObject();
            json["app"] = AppInfo.Product;
            json["version"] = AppInfo.Version;
            json["engineVersion"] = AppInfo.Version;
            json["installed"] = _installed;
            bool running = _runtime != null && _runtime.Running && _runtime.ProcessesAlive();
            bool healthy = running && _runtime.Healthy && _healthFailures < 3;
            json["running"] = running;
            json["healthy"] = healthy;
            string state = "disconnected";
            if (!_installed) state = "not_installed";
            else if (_runtime != null && _runtime.Running) state = healthy ? "connected" : "degraded";
            else if (_desiredRunning) state = "connecting";
            json["state"] = state;

            string mode = _runtime != null && _runtime.Running ? _runtime.EffectiveMode : _scope.Mode;
            if (mode == "auto") mode = "auto";
            json["mode"] = mode;
            json["modeLabel"] = mode == "warp" ? "WARP" : (mode == "dpi" ? "DPI" : "Otomatik");
            json["autoMode"] = _scope.Mode == "auto";

            if (_runtime != null && _runtime.Endpoint != null)
            {
                var endpoint = new JsonObject();
                endpoint["address"] = _runtime.Endpoint.Address;
                endpoint["port"] = _runtime.Endpoint.Port;
                endpoint["ms"] = _runtime.LatencyMs;
                json["endpoint"] = endpoint;
            }
            else
            {
                json["endpoint"] = null;
            }

            bool fragRunning = _runtime != null && !_runtime.IsWarp && _runtime.Frag != null && !_runtime.Frag.HasExited;
            json["fragPort"] = fragRunning ? _runtime.FragPort : 0;
            long[] tun = Network.TunBytes(AppInfo.TunName);
            var tunJson = new JsonObject();
            tunJson["name"] = AppInfo.TunName;
            tunJson["present"] = Network.TunPresent(AppInfo.TunName);
            tunJson["status"] = tunJson.GetBool("present", false) ? "Up" : "Down";
            tunJson["rxBytes"] = tun[0];
            tunJson["txBytes"] = tun[1];
            json["tun"] = tunJson;

            var dns = new JsonObject();
            dns["ok"] = healthy;
            dns["ms"] = _dnsMs;
            dns["detail"] = "1.1.1.1 · DoH";
            json["dns"] = dns;

            var internet = new JsonObject();
            internet["ok"] = _internetOk;
            internet["ms"] = _internetMs;
            json["internet"] = internet;

            var latency = new JsonObject();
            latency["ok"] = _runtime != null && _runtime.LatencyMs > 0;
            latency["ms"] = _runtime == null ? -1 : _runtime.LatencyMs;
            var samples = new List<object>();
            lock (_sync) { foreach (int value in _latencySamples) samples.Add(value); }
            latency["samples"] = samples;
            json["latency"] = latency;

            json["publicIp"] = _publicIp;
            json["provider"] = _provider;

            var traffic = new JsonObject();
            traffic["rx"] = _sessionRx;
            traffic["tx"] = _sessionTx;
            traffic["rxBps"] = _rateDown;
            traffic["txBps"] = _rateUp;
            traffic["todayRx"] = _stats.Rx;
            traffic["todayTx"] = _stats.Tx;
            json["traffic"] = traffic;

            var scope = new JsonObject();
            scope["allApps"] = _scope.AllApps;
            var profiles = new List<object>();
            foreach (ScopeProfile profile in _scope.Profiles)
            {
                var entry = new JsonObject();
                entry["id"] = profile.Id;
                entry["name"] = profile.Name;
                entry["kind"] = profile.Kind;
                entry["enabled"] = profile.Enabled;
                entry["summary"] = profile.Summary();
                entry["exe"] = profile.Exe;
                entry["family"] = profile.Family;
                entry["processCount"] = profile.ProcessNames.Count;
                entry["domainCount"] = profile.DomainSuffixes.Count;
                profiles.Add(entry);
            }
            scope["profiles"] = profiles;
            var browserJson = new JsonObject();
            if (_browser != null)
            {
                browserJson["ok"] = _browser.Ok;
                browserJson["name"] = _browser.Name;
                browserJson["family"] = _browser.Family;
                browserJson["exe"] = _browser.Exe;
            }
            scope["browser"] = browserJson;
            json["scope"] = scope;

            var host = new JsonObject();
            host["running"] = true;
            host["pid"] = Native.CurrentProcessId;
            host["uptimeSec"] = (long)(DateTime.Now - _hostStarted).TotalSeconds;
            host["controlPort"] = _controlPort;
            json["host"] = host;

            var tasks = new List<object>();
            tasks.Add(TaskJson(AppInfo.TaskHost, "Running"));
            tasks.Add(TaskJson(AppInfo.TaskGuard, "Ready"));
            json["tasks"] = tasks;

            var paused = new List<object>();
            foreach (PausedApp app in _settings.PausedApps) paused.Add(app.App);
            json["pausedApps"] = paused;

            var heal = new JsonObject();
            heal["lastRun"] = _lastHeal == DateTime.MinValue ? "" : _lastHeal.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            heal["status"] = _lastHealStatus;
            heal["repairs"] = _repairs;
            json["heal"] = heal;

            var top = new List<object>();
            lock (_topApps)
            {
                var order = new List<KeyValuePair<string, long[]>>(_topApps);
                order.Sort(delegate(KeyValuePair<string, long[]> a, KeyValuePair<string, long[]> b)
                {
                    return (b.Value[0] + b.Value[1]).CompareTo(a.Value[0] + a.Value[1]);
                });
                int count = 0;
                foreach (var pair in order)
                {
                    if (count++ >= 5) break;
                    var app = new JsonObject();
                    app["name"] = pair.Key;
                    app["rx"] = pair.Value[0];
                    app["tx"] = pair.Value[1];
                    top.Add(app);
                }
            }
            json["topApps"] = top;

            json["lastError"] = _runtime == null ? "" : _runtime.LastError;
            var engineSettings = new JsonObject();
            engineSettings["autoConnect"] = _settings.AutoConnect;
            engineSettings["autoFallback"] = _settings.AutoFallback;
            engineSettings["fragMode"] = _settings.FragMode;
            json["engine"] = engineSettings;
            json["updatedAt"] = Util.Now();
            return json;
        }

        public JsonObject ScopeJson()
        {
            return _scope == null ? ScopeConfig.Default().ToJson() : _scope.ToJson();
        }

        private JsonObject TaskJson(string name, string state)
        {
            var json = new JsonObject();
            json["name"] = name;
            json["state"] = state;
            return json;
        }

        public void WriteState()
        {
            try
            {
                Json.WriteFile(Paths.StatePath, Snapshot(), true);
            }
            catch { }
        }

        // ------------------------------------------------------------ commands --
        public JsonObject Command(JsonObject request)
        {
            string action = request.GetString("action", "");
            var response = new JsonObject();
            response["ok"] = false;
            lock (_commandLock)
            {
                _commandActive = true;
                try
                {
                    if (action == "connect")
                    {
                        string mode = request.GetString("mode", _scope.Mode);
                        JsonObject scopeJson = request.GetObject("scope");
                        if (scopeJson != null)
                        {
                            ScopeConfig incoming = ScopeConfig.FromJson(scopeJson);
                            if (incoming != null) { _scope = incoming; _scope.Validate(); }
                        }
                        _scope.Mode = NormalizeMode(mode);
                        _scope.Save();
                        _installed = true;
                        _settings.Installed = true;
                        DetectBrowser();
                        ResetConnectionMetrics();
                        bool ok = _runtime.Start(_scope, _scope.Mode, request.GetString("endpoint", ""), true, _settings);
                        _desiredRunning = ok;
                        _settings.LastMode = _runtime.EffectiveMode;
                        _settings.Save();
                        if (ok) { RefreshIdentity(); AddEvent("connect", "Bağlandı · " + _runtime.EffectiveMode.ToUpperInvariant()); }
                        else AddEvent("error", _runtime.LastError);
                        response["ok"] = ok;
                        response["message"] = ok ? "Bağlandı" : _runtime.LastError;
                    }
                    else if (action == "disconnect")
                    {
                        _runtime.Stop(true, _settings);
                        _desiredRunning = false;
                        _settings.Save();
                        AddEvent("disconnect", "Bağlantı kesildi");
                        response["ok"] = true;
                        response["message"] = "Bağlantı kesildi";
                    }
                    else if (action == "repair")
                    {
                        _repairs++;
                        _lastHeal = DateTime.Now;
                        _lastHealStatus = "repaired";
                        bool wasRunning = _runtime.Running;
                        string mode = _runtime.Running ? _runtime.EffectiveMode : _scope.Mode;
                        _runtime.Stop(false, _settings);
                        ResetConnectionMetrics();
                        bool ok = _runtime.Start(_scope, mode, "", false, _settings);
                        _desiredRunning = ok;
                        if (ok) { RefreshIdentity(); AddEvent("heal", "Tünel onarıldı"); }
                        else AddEvent("error", "Onarım başarısız: " + _runtime.LastError);
                        response["ok"] = ok;
                        response["message"] = ok ? "Onarıldı" : _runtime.LastError;
                    }
                    else if (action == "reconnect")
                    {
                        _runtime.Stop(false, _settings);
                        ResetConnectionMetrics();
                        bool ok = _runtime.Start(_scope, _scope.Mode, "", false, _settings);
                        _desiredRunning = ok;
                        if (ok) { RefreshIdentity(); AddEvent("connect", "Yeniden bağlandı"); }
                        response["ok"] = ok;
                        response["message"] = ok ? "Yeniden bağlandı" : _runtime.LastError;
                    }
                    else if (action == "set-mode")
                    {
                        _scope.Mode = NormalizeMode(request.GetString("mode", "auto"));
                        _scope.Save();
                        AddEvent("mode", "Mod: " + _scope.Mode);
                        response["ok"] = true;
                        if (_runtime.Running)
                        {
                            ResetConnectionMetrics();
                            bool ok = _runtime.Start(_scope, _scope.Mode, "", false, _settings);
                            _desiredRunning = ok;
                            if (ok) RefreshIdentity();
                            response["ok"] = ok;
                            response["message"] = ok ? "Mod değişti" : _runtime.LastError;
                        }
                    }
                    else if (action == "set-scope")
                    {
                        JsonObject scopeJson = request.GetObject("scope");
                        if (scopeJson == null) throw new FormatException("scope eksik");
                        ScopeConfig incoming = ScopeConfig.FromJson(scopeJson);
                        if (incoming == null) throw new FormatException("scope geçersiz");
                        _scope = incoming;
                        _scope.Validate();
                        _scope.Save();
                        AddEvent("scope", "Kapsam güncellendi");
                        response["ok"] = true;
                        if (_runtime.Running)
                        {
                            ResetConnectionMetrics();
                            bool ok = _runtime.Start(_scope, _runtime.EffectiveMode, "", false, _settings);
                            _desiredRunning = ok;
                            if (ok) RefreshIdentity();
                            response["ok"] = ok;
                            response["message"] = ok ? "Kapsam uygulandı" : _runtime.LastError;
                        }
                    }
                    else if (action == "test-endpoints")
                    {
                        WarpAccount account = Warp.EnsureAccount(false, false);
                        List<EndpointProbe> probes = EndpointSelector.TestAll(account, Paths.SingBoxPath, 10, true);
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
                        response["endpoints"] = list;
                        response["ok"] = true;
                    }
                    else if (action == "detect-browser")
                    {
                        DetectBrowser();
                        response["ok"] = _browser != null && _browser.Ok;
                        response["browser"] = _browser == null ? null : _browser.ToJson();
                        if (_runtime.Running)
                        {
                            bool ok = _runtime.Start(_scope, _runtime.EffectiveMode, "", false, _settings);
                            _desiredRunning = ok;
                            if (ok) RefreshIdentity();
                        }
                    }
                    else if (action == "diagnose")
                    {
                        response["diagnostics"] = Diagnostics.Run(_runtime, _scope, _browser);
                        response["ok"] = true;
                    }
                    else if (action == "clear-stats")
                    {
                        lock (_statsLock)
                        {
                            _stats.Rx = 0;
                            _stats.Tx = 0;
                            _stats.History = new List<JsonObject>();
                        }
                        _sessionRx = 0;
                        _sessionTx = 0;
                        SaveStats();
                        AddEvent("stats", "Trafik sayaçları sıfırlandı");
                        response["ok"] = true;
                    }
                    else if (action == "shutdown")
                    {
                        response["ok"] = true;
                        _shutdown = true;
                    }
                    else if (action == "set-settings")
                    {
                        _settings.AutoConnect = request.GetBool("autoConnect", _settings.AutoConnect);
                        _settings.AutoFallback = request.GetBool("autoFallback", _settings.AutoFallback);
                        _settings.Save();
                        response["ok"] = true;
                    }
                    else
                    {
                        response["message"] = "bilinmeyen işlem: " + action;
                    }
                }
                catch (Exception ex)
                {
                    response["ok"] = false;
                    response["message"] = ex.Message;
                    AddEvent("error", ex.Message);
                }
                finally
                {
                    _commandActive = false;
                }
            }
            try { response["snapshot"] = Snapshot(); } catch { }
            return response;
        }

        private static string NormalizeMode(string mode)
        {
            if (mode == "warp" || mode == "dpi") return mode;
            return "auto";
        }

        // ---------------------------------------------------------------- host --
        public int RunHost(bool bootMode)
        {
            bool created;
            _hostMutex = new Mutex(true, @"Global\NestOfNET.Host", out created);
            if (!created)
            {
                Console.Error.WriteLine("NestOfNET motoru zaten çalışıyor.");
                return 8;
            }
            Initialize(bootMode);
            _controlPort = Network.FreeTcpPort(AppInfo.ControlPort);
            _server = new ControlServer(this, _controlPort, _token);
            try
            {
                _server.Start();
            }
            catch (Exception ex)
            {
                Log.Error("Kontrol sunucusu başlatılamadı: " + ex.Message);
                return 7;
            }
            _controlPort = _server.Port;
            Log.Ok("NestOfNET motoru hazır · kontrol 127.0.0.1:" + _controlPort);
            AddEvent("host", "Motor başladı");
            try { File.WriteAllText(Paths.HostPidPath, Native.CurrentProcessId.ToString()); } catch { }
            WriteState();
            SystemAccess.AllowUsersRead(Paths.StatePath);

            var probeThread = new Thread(ProbeLoop);
            probeThread.IsBackground = true;
            probeThread.Start();

            if (bootMode && _settings.AutoConnect && _installed && _scope.Profiles.Count > 0)
            {
                Log.Info("Başlangıçta bağlanma açık; 6 saniye içinde bağlanılacak");
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Thread.Sleep(6000);
                    if (_shutdown || _runtime.Running) return;
                    lock (_commandLock)
                    {
                        if (_shutdown || _runtime.Running) return;
                        bool ok = _runtime.Start(_scope, _scope.Mode, "", true, _settings);
                        _desiredRunning = ok;
                        _settings.LastMode = _runtime.EffectiveMode;
                        _settings.Save();
                        AddEvent(ok ? "connect" : "error", ok ? "Başlangıçta bağlandı" : _runtime.LastError);
                    }
                });
            }

            var lastStateWrite = DateTime.MinValue;
            while (!_shutdown)
            {
                try
                {
                    Watchdog();
                    SampleTraffic();
                    if ((DateTime.Now - lastStateWrite).TotalSeconds >= 2)
                    {
                        WriteState();
                        lastStateWrite = DateTime.Now;
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("Döngü hatası: " + ex.Message);
                }
                Thread.Sleep(1000);
            }

            Log.Info("Motor kapatılıyor");
            try { _runtime.Stop(true, _settings); } catch { }
            _desiredRunning = false;
            _settings.Save();
            WriteState();
            SaveStats();
            try { _server.Stop(); } catch { }
            try { if (File.Exists(Paths.HostPidPath)) File.Delete(Paths.HostPidPath); } catch { }
            try { if (File.Exists(Paths.TokenPath)) File.Delete(Paths.TokenPath); } catch { }
            try { if (_hostMutex != null) _hostMutex.ReleaseMutex(); } catch { }
            return 0;
        }

        public void RequestShutdown() { _shutdown = true; }

        // ------------------------------------------------------------- helpers --
        public JsonObject LogsJson(string name, int tail)
        {
            string path;
            switch (name)
            {
                case "tunnel": path = Paths.TunnelLogPath; break;
                case "frag": path = Paths.FragLogPath; break;
                case "guard": path = Paths.GuardLogPath; break;
                default: path = Paths.HostLogPath; break;
            }
            var json = new JsonObject();
            json["name"] = name;
            json["path"] = path;
            json["lines"] = Util.ToObjectArray(Util.TailLines(path, Math.Max(20, Math.Min(2000, tail))));
            return json;
        }

        public void SetBrowser(BrowserInfo browser)
        {
            _browser = browser;
            if (browser != null && browser.Ok)
            {
                _scope.ApplyBrowser(browser);
                _scope.Save();
            }
        }

        public JsonObject DiagnosticsJson()
        {
            return Diagnostics.Run(_runtime, _scope, _browser);
        }
    }
}
