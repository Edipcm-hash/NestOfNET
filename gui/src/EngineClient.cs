using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using NestOfNET.Engine;

namespace NestOfNET
{
    internal sealed class EngineClient
    {
        private static readonly HttpClient Http = CreateClient();
        private int _port;
        private string _token = "";

        private static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler();
            handler.UseProxy = false;
            var client = new HttpClient(handler);
            client.Timeout = TimeSpan.FromSeconds(130);
            try { client.DefaultRequestHeaders.UserAgent.ParseAdd("NestOfNET-GUI/1.0"); } catch { }
            return client;
        }

        public bool HostOnline { get { return _port > 0; } }
        public int Port { get { return _port; } }

        public bool Discover()
        {
            if (_port > 0 && Ping(_port)) return true;
            _port = 0;
            _token = ReadToken();
            if (string.IsNullOrEmpty(_token)) return false;
            int preferred = 0;
            try
            {
                JsonObject state = Json.ReadFile(GuiPaths.StatePath);
                JsonObject host = state == null ? null : state.GetObject("host");
                if (host != null) preferred = host.GetInt("controlPort", 0);
            }
            catch { }
            var ports = new List<int>();
            if (preferred > 0) ports.Add(preferred);
            for (int i = 0; i < 10; i++)
            {
                int port = 9098 + i;
                if (!ports.Contains(port)) ports.Add(port);
            }
            foreach (int port in ports)
            {
                if (Ping(port)) { _port = port; return true; }
            }
            return false;
        }

        private static bool Ping(int port)
        {
            try
            {
                using (var cts = new CancellationTokenSource(350))
                using (HttpResponseMessage response = Http.GetAsync("http://127.0.0.1:" + port + "/v1/ping", cts.Token).GetAwaiter().GetResult())
                {
                    if (!response.IsSuccessStatusCode) return false;
                    string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    return body.IndexOf("NestOfNET", StringComparison.Ordinal) >= 0;
                }
            }
            catch { return false; }
        }

        private static string ReadToken()
        {
            try
            {
                if (!File.Exists(GuiPaths.TokenPath)) return "";
                return File.ReadAllText(GuiPaths.TokenPath).Trim();
            }
            catch { return ""; }
        }

        private JsonObject Get(string path)
        {
            if (_port <= 0 && !Discover()) return null;
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1:" + _port + path))
                {
                    request.Headers.TryAddWithoutValidation("X-Nest-Token", _token);
                    using (HttpResponseMessage response = Http.SendAsync(request).GetAwaiter().GetResult())
                    {
                        if (!response.IsSuccessStatusCode) return null;
                        string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        return Json.TryParseObject(body);
                    }
                }
            }
            catch { _port = 0; return null; }
        }

        public Snapshot Status()
        {
            JsonObject status = Get("/v1/status");
            if (status != null) return Snapshot.From(status);
            JsonObject state = Json.ReadFile(GuiPaths.StatePath);
            if (state != null)
            {
                JsonObject host = state.GetObject("host");
                if (host == null) { host = new JsonObject(); state["host"] = host; }
                host["running"] = false;
                Snapshot snapshot = Snapshot.From(state);
                snapshot.Running = false;
                snapshot.Healthy = false;
                if (snapshot.Installed) snapshot.State = "disconnected";
                return snapshot;
            }
            var minimal = new JsonObject();
            minimal["app"] = "NestOfNET";
            minimal["version"] = GuiPaths.Version;
            minimal["installed"] = false;
            minimal["running"] = false;
            minimal["healthy"] = false;
            minimal["state"] = "not_installed";
            minimal["mode"] = "auto";
            minimal["modeLabel"] = "Otomatik";
            minimal["scope"] = new JsonObject()
                .Add("allApps", false)
                .Add("profiles", new object[0]);
            return Snapshot.From(minimal);
        }

        public JsonObject Traffic()
        {
            return Get("/v1/traffic");
        }

        public JsonObject Stats()
        {
            return Get("/v1/stats");
        }

        public JsonObject Scope()
        {
            return Get("/v1/scope");
        }

        public JsonObject Profiles()
        {
            return Get("/v1/profiles");
        }

        public JsonObject Events(int after)
        {
            return Get("/v1/events?after=" + after);
        }

        public JsonObject Logs(string name, int tail)
        {
            return Get("/v1/logs?name=" + Uri.EscapeDataString(name) + "&tail=" + tail);
        }

        public JsonObject Command(string action, JsonObject extra)
        {
            if (_port <= 0 && !Discover()) return null;
            try
            {
                var body = new JsonObject();
                body["action"] = action;
                if (extra != null)
                {
                    foreach (var pair in extra) body[pair.Key] = pair.Value;
                }
                using (var content = new StringContent(Json.Serialize(body, false), Encoding.UTF8, "application/json"))
                using (var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:" + _port + "/v1/command"))
                {
                    request.Content = content;
                    request.Headers.TryAddWithoutValidation("X-Nest-Token", _token);
                    using (HttpResponseMessage response = Http.SendAsync(request).GetAwaiter().GetResult())
                    {
                        string text = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        return Json.TryParseObject(text);
                    }
                }
            }
            catch { return null; }
        }

        public JsonObject Command(string action) { return Command(action, null); }

        public BrowserInfoView DetectBrowser()
        {
            CliResult result = RunCli("--detect --json", 20000);
            if (result.ExitCode != 0 || string.IsNullOrEmpty(result.StdOut)) return null;
            JsonObject json = Json.TryParseObject(result.StdOut);
            return json == null ? null : BrowserInfoView.From(json);
        }

        public string LastProgress()
        {
            try
            {
                if (!File.Exists(GuiPaths.ProgressPath)) return "";
                string all = File.ReadAllText(GuiPaths.ProgressPath);
                string[] lines = all.Replace("\r\n", "\n").Split('\n');
                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    if (string.IsNullOrEmpty(lines[i])) continue;
                    JsonObject json = Json.TryParseObject(lines[i]);
                    if (json == null) continue;
                    string message = json.GetString("message", "");
                    if (json.GetBool("final", false)) return message;
                    if (!string.IsNullOrEmpty(message)) return message;
                }
            }
            catch { }
            return "";
        }

        public int RunCliElevated(string arguments, int timeoutMs)
        {
            string engine = GuiPaths.ResolveEngine();
            if (!File.Exists(engine)) return -1;
            try
            {
                var info = new ProcessStartInfo(engine, arguments);
                info.UseShellExecute = true;
                info.Verb = "runas";
                info.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process process = Process.Start(info))
                {
                    if (process == null) return -1;
                    if (!process.WaitForExit(timeoutMs))
                    {
                        try { process.Kill(); } catch { }
                        return -1;
                    }
                    return process.ExitCode;
                }
            }
            catch (Win32Exception ex)
            {
                return ex.NativeErrorCode == 1223 ? -2 : -1;
            }
            catch { return -1; }
        }

        public CliResult RunCli(string arguments, int timeoutMs)
        {
            var result = new CliResult();
            string engine = GuiPaths.ResolveEngine();
            if (!File.Exists(engine)) { result.Error = "motor bulunamadı"; return result; }
            try
            {
                var info = new ProcessStartInfo(engine, arguments);
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                info.StandardOutputEncoding = Encoding.UTF8;
                info.StandardErrorEncoding = Encoding.UTF8;
                using (Process process = Process.Start(info))
                {
                    if (process == null) return result;
                    var stdout = new StringBuilder();
                    var stderr = new StringBuilder();
                    var done = new ManualResetEventSlim(false);
                    Thread reader = new Thread(delegate()
                    {
                        try { stdout.Append(process.StandardOutput.ReadToEnd()); } catch { }
                        try { stderr.Append(process.StandardError.ReadToEnd()); } catch { }
                        done.Set();
                    });
                    reader.IsBackground = true;
                    reader.Start();
                    if (!process.WaitForExit(timeoutMs))
                    {
                        try { process.Kill(); } catch { }
                        result.TimedOut = true;
                    }
                    done.Wait(500);
                    result.ExitCode = result.TimedOut ? -1 : process.ExitCode;
                    result.StdOut = stdout.ToString();
                    result.StdErr = stderr.ToString();
                }
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
                result.ExitCode = -1;
            }
            return result;
        }

        public string EnginePath { get { return GuiPaths.ResolveEngine(); } }

        public bool EngineBeside
        {
            get { return File.Exists(GuiPaths.EnginePath) || File.Exists(GuiPaths.DataEnginePath); }
        }
    }

    internal sealed class CliResult
    {
        public int ExitCode = -1;
        public string StdOut = "";
        public string StdErr = "";
        public string Error = "";
        public bool TimedOut;

        public bool Ok { get { return ExitCode == 0; } }
    }
}
