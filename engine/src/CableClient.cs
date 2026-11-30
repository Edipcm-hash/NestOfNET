using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace NestOfNET.Engine
{
    /// <summary>
    /// Talks to a running cable-engine host: starts it, asks for status and sends commands.
    /// This replaces the sing-box process + config.json + Clash API surface.
    /// </summary>
    internal sealed class CableStatus
    {
        public bool Running;
        public string Mode = "";
        public bool Healthy;
        public int LatencyMs = -1;
        public int Connections;
        public long PacketsIn;
        public long PacketsOut;
        public long BytesUp;
        public long BytesDown;
        public long RxBps;
        public long TxBps;
        public int HandshakeMs = -1;
        public string Endpoint = "";
        public string Error = "";
        public List<string> TopApps = new List<string>();
        public List<long> History = new List<long>();
        public string Json = "";
    }

    internal sealed class CableClient : IDisposable
    {
        public const int DefaultPort = 9098;

        private readonly int _port;
        private readonly string _token;
        private Process _process;
        private int _actualPort;

        public CableClient(int port, string token)
        {
            _port = port;
            _token = token ?? "";
        }

        public Process Process { get { return _process; } }
        public int Port { get { return _actualPort > 0 ? _actualPort : _port; } }
        public bool Started { get { return _process != null && !_process.HasExited; } }

        /// <summary>Starts the host and waits until its API answers.</summary>
        public bool Start(string executable, string accountPath, string scopeFile, List<string> scopeNames, List<string> domains, out string error)
        {
            error = "";
            if (!File.Exists(executable)) { error = "cable.exe yok: " + executable; return false; }
            string arguments = "--host --port " + _port.ToString(CultureInfo.InvariantCulture) +
                               " --adapter " + Shell.Quote(AppInfo.TunName);
            if (!string.IsNullOrEmpty(_token)) arguments += " --token " + Shell.Quote(_token);
            if (!string.IsNullOrEmpty(accountPath)) arguments += " --account " + Shell.Quote(accountPath);
            if (!string.IsNullOrEmpty(scopeFile)) arguments += " --scope-file " + Shell.Quote(scopeFile);
            else if (scopeNames != null && scopeNames.Count > 0) arguments += " --scope " + Shell.Quote(string.Join(",", scopeNames.ToArray()));
            if (domains != null && domains.Count > 0) arguments += " --domains " + Shell.Quote(string.Join(",", domains.ToArray()));

            try
            {
                _process = Shell.StartHidden(executable, arguments);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }

            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 8000)
            {
                if (_process.HasExited) { error = "host erken kapandı (kod " + _process.ExitCode + ")"; return false; }
                CableStatus status = TryStatus();
                if (status != null && status.Json.Length > 0)
                {
                    _actualPort = _port;
                    return true;
                }
                Thread.Sleep(150);
            }
            error = "host API açılmadı";
            return false;
        }

        public CableStatus TryStatus()
        {
            Dictionary<string, string> headers = null;
            if (!string.IsNullOrEmpty(_token))
            {
                headers = new Dictionary<string, string>();
                headers["X-Cable-Token"] = _token;
            }
            WebResult result = Web.Get("http://127.0.0.1:" + _port + "/v1/status", 3, headers);
            if (!result.Ok) return null;
            JsonObject json = Json.TryParseObject(result.Body);
            if (json == null) return null;
            var status = new CableStatus();
            status.Json = result.Body;
            status.Running = json.GetBool("running", false);
            status.Mode = json.GetString("mode", "");
            status.Healthy = json.GetBool("healthy", false);
            status.LatencyMs = json.GetInt("latencyMs", -1);
            status.Connections = json.GetInt("connections", 0);
            status.PacketsIn = json.GetLong("packetsIn", 0);
            status.PacketsOut = json.GetLong("packetsOut", 0);
            status.BytesUp = json.GetLong("bytesUp", 0);
            status.BytesDown = json.GetLong("bytesDown", 0);
            status.RxBps = json.GetLong("rxBps", 0);
            status.TxBps = json.GetLong("txBps", 0);
            status.HandshakeMs = json.GetInt("handshakeMs", -1);
            status.Endpoint = json.GetString("endpoint", "");
            status.Error = json.GetString("error", "");
            foreach (object item in json.GetArray("topApps"))
            {
                JsonObject app = item as JsonObject;
                if (app == null) continue;
                string name = app.GetString("name", "");
                if (name.Length == 0 || name == "bilinmiyor") continue;
                status.TopApps.Add(name);
            }
            foreach (object item in json.GetArray("history"))
            {
                if (item == null) continue;
                long value;
                if (long.TryParse(Convert.ToString(item, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                    status.History.Add(value);
            }
            return status;
        }

        public bool Connect(string mode, out string error)
        {
            return Command("{\"action\":\"connect\",\"mode\":\"" + (mode ?? "auto") + "\"}", out error);
        }

        public bool Disconnect()
        {
            string ignored;
            return Command("{\"action\":\"disconnect\"}", out ignored);
        }

        public bool SetScope(string processes, string domains)
        {
            string ignored;
            return Command("{\"action\":\"set-scope\",\"processes\":\"" + processes + "\",\"domains\":\"" + domains + "\"}", out ignored);
        }

        public bool Command(string body, out string error)
        {
            error = "";
            Dictionary<string, string> headers = new Dictionary<string, string>();
            headers["Content-Type"] = "application/json";
            if (!string.IsNullOrEmpty(_token)) headers["X-Cable-Token"] = _token;
            WebResult result = Web.PostJson("http://127.0.0.1:" + _port + "/v1/command", body, headers, 60);
            if (!result.Ok) { error = result.Error; return false; }
            JsonObject json = Json.TryParseObject(result.Body);
            if (json == null) { error = "yanıt JSON değil"; return false; }
            if (!json.GetBool("ok", false)) { error = json.GetString("error", "komut reddedildi"); return false; }
            return true;
        }

        public void Stop()
        {
            if (_process == null) return;
            try
            {
                if (!_process.HasExited)
                {
                    string ignored;
                    Command("{\"action\":\"shutdown\"}", out ignored);
                    if (!_process.WaitForExit(4000))
                    {
                        _process.Kill();
                        _process.WaitForExit(3000);
                    }
                }
            }
            catch { }
            finally
            {
                _process = null;
            }
        }

        public void Dispose() { Stop(); }

        // ------------------------------------------------------------- probe ----
        public sealed class ProbeResult
        {
            public string Address = "";
            public int Port;
            public bool Ok;
            public int HandshakeMs = -1;
            public int DnsMs = -1;
            public string Answer = "";
            public string Error = "";
        }

        /// <summary>Measures WARP endpoints with the engine itself (no process per candidate).</summary>
        public static List<ProbeResult> Probe(string executable, string accountPath, int limit, int timeoutSec)
        {
            var results = new List<ProbeResult>();
            if (!File.Exists(executable) || !File.Exists(accountPath)) return results;
            string arguments = "--probe --json --limit " + limit.ToString(CultureInfo.InvariantCulture) +
                               " --account " + Shell.Quote(accountPath);
            ProcessResult run = Shell.Run(executable, arguments, timeoutSec * 1000);
            if (string.IsNullOrEmpty(run.Output)) return results;
            int start = run.Output.IndexOf('[');
            if (start < 0) return results;
            JsonObject[] rows = Json.TryParseArray(run.Output.Substring(start));
            if (rows == null) return results;
            foreach (JsonObject row in rows)
            {
                var probe = new ProbeResult();
                probe.Address = row.GetString("address", "");
                probe.Port = row.GetInt("port", 0);
                probe.Ok = row.GetBool("ok", false);
                probe.HandshakeMs = row.GetInt("handshakeMs", -1);
                probe.DnsMs = row.GetInt("dnsMs", -1);
                probe.Answer = row.GetString("answer", "");
                probe.Error = row.GetString("error", "");
                results.Add(probe);
            }
            return results;
        }
    }
}


