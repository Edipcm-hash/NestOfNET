using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;

namespace NestOfNET.Engine
{
    internal sealed class ControlClient : IDisposable
    {
        private readonly HttpClient _client;
        private readonly string _token;
        public int Port { get; private set; }

        private ControlClient(int port, string token)
        {
            Port = port;
            _token = token;
            var handler = new HttpClientHandler();
            handler.UseProxy = false;
            _client = new HttpClient(handler);
            _client.Timeout = TimeSpan.FromSeconds(120);
            try { _client.DefaultRequestHeaders.Add("X-Nest-Token", token); } catch { }
        }

        public static string ReadToken()
        {
            try
            {
                if (!System.IO.File.Exists(Paths.TokenPath)) return "";
                return System.IO.File.ReadAllText(Paths.TokenPath).Trim();
            }
            catch { return ""; }
        }

        public static bool Ping(int port, int timeoutMs)
        {
            try
            {
                using (var handler = new HttpClientHandler())
                using (var client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromMilliseconds(Math.Max(200, timeoutMs));
                    HttpResponseMessage response = client.GetAsync("http://127.0.0.1:" + port + "/v1/ping").GetAwaiter().GetResult();
                    if (!response.IsSuccessStatusCode) return false;
                    string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    return body.IndexOf("NestOfNET", StringComparison.Ordinal) >= 0;
                }
            }
            catch { return false; }
        }

        public static ControlClient Discover()
        {
            string token = ReadToken();
            if (string.IsNullOrEmpty(token)) return null;

            int preferred = 0;
            try
            {
                JsonObject state = Json.ReadFile(Paths.StatePath);
                JsonObject host = state == null ? null : state.GetObject("host");
                if (host != null) preferred = host.GetInt("controlPort", 0);
            }
            catch { }

            var ports = new List<int>();
            if (preferred > 0) ports.Add(preferred);
            for (int i = 0; i < 10; i++)
            {
                int port = AppInfo.ControlPort + i;
                if (!ports.Contains(port)) ports.Add(port);
            }
            foreach (int port in ports)
            {
                if (Ping(port, 350)) return new ControlClient(port, token);
            }
            return null;
        }

        public static ControlClient Wait(int timeoutMs)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                ControlClient client = Discover();
                if (client != null) return client;
                Thread.Sleep(500);
            }
            return null;
        }

        public JsonObject Get(string path)
        {
            try
            {
                HttpResponseMessage response = _client.GetAsync("http://127.0.0.1:" + Port + path).GetAwaiter().GetResult();
                string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                return Json.TryParseObject(body);
            }
            catch { return null; }
        }

        public JsonObject Post(JsonObject body)
        {
            try
            {
                var content = new StringContent(Json.Serialize(body, false), Encoding.UTF8, "application/json");
                HttpResponseMessage response = _client.PostAsync("http://127.0.0.1:" + Port + "/v1/command", content).GetAwaiter().GetResult();
                string text = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                return Json.TryParseObject(text);
            }
            catch { return null; }
        }

        public JsonObject Command(string action)
        {
            var body = new JsonObject();
            body["action"] = action;
            return Post(body);
        }

        public void Dispose()
        {
            try { _client.Dispose(); } catch { }
        }
    }
}
