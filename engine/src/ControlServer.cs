using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace NestOfNET.Engine
{
    internal sealed class ControlServer
    {
        private readonly Supervisor _supervisor;
        private readonly string _token;
        private HttpListener _listener;
        private Thread _thread;
        private volatile bool _running;
        private int _port;

        public int Port { get { return _port; } }

        public ControlServer(Supervisor supervisor, int preferredPort, string token)
        {
            _supervisor = supervisor;
            _port = preferredPort;
            _token = token;
        }

        public void Start()
        {
            Exception last = null;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                int port = _port + attempt;
                try
                {
                    var listener = new HttpListener();
                    listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                    listener.Start();
                    _listener = listener;
                    _port = port;
                    last = null;
                    break;
                }
                catch (Exception ex)
                {
                    last = ex;
                }
            }
            if (_listener == null) throw new InvalidOperationException("Kontrol portu açılamadı: " + (last == null ? "" : last.Message));

            _running = true;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "NestControl";
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            try { if (_listener != null) _listener.Stop(); } catch { }
            try { if (_listener != null) _listener.Close(); } catch { }
        }

        private void Loop()
        {
            while (_running)
            {
                HttpListenerContext context = null;
                try
                {
                    context = _listener.GetContext();
                }
                catch (HttpListenerException)
                {
                    if (!_running) break;
                    continue;
                }
                catch (ObjectDisposedException) { break; }
                catch { continue; }

                HttpListenerContext captured = context;
                ThreadPool.QueueUserWorkItem(delegate { Handle(captured); });
            }
        }

        private void Handle(HttpListenerContext context)
        {
            try
            {
                string path = context.Request.Url.AbsolutePath;
                string method = context.Request.HttpMethod;

                if (path == "/v1/ping")
                {
                    var ping = new JsonObject();
                    ping["app"] = AppInfo.Product;
                    ping["version"] = AppInfo.Version;
                    ping["pid"] = Native.CurrentProcessId;
                    Write(context, 200, ping);
                    return;
                }

                string token = context.Request.Headers["X-Nest-Token"];
                if (string.IsNullOrEmpty(token))
                {
                    string query = context.Request.Url.Query;
                    int index = query.IndexOf("token=", StringComparison.OrdinalIgnoreCase);
                    if (index >= 0)
                    {
                        token = query.Substring(index + 6);
                        int amp = token.IndexOf('&');
                        if (amp >= 0) token = token.Substring(0, amp);
                    }
                }
                if (!string.Equals(token, _token, StringComparison.Ordinal))
                {
                    Write(context, 401, Error("yetkisiz"));
                    return;
                }

                if (method == "GET" && path == "/v1/status")
                {
                    Write(context, 200, _supervisor.Snapshot());
                    return;
                }
                if (method == "GET" && path == "/v1/scope")
                {
                    Write(context, 200, _supervisor.ScopeJson());
                    return;
                }
                if (method == "GET" && path == "/v1/profiles")
                {
                    Write(context, 200, _supervisor.ProfilesJson());
                    return;
                }
                if (method == "GET" && path == "/v1/traffic")
                {
                    Write(context, 200, _supervisor.TrafficJson());
                    return;
                }
                if (method == "GET" && path == "/v1/stats")
                {
                    Write(context, 200, _supervisor.StatsJson());
                    return;
                }
                if (method == "GET" && path == "/v1/endpoints")
                {
                    Write(context, 200, EndpointCache.SnapshotJson());
                    return;
                }
                if (method == "GET" && path == "/v1/events")
                {
                    int after = QueryInt(context, "after", 0);
                    Write(context, 200, _supervisor.EventsJson(after));
                    return;
                }
                if (method == "GET" && path == "/v1/logs")
                {
                    string name = QueryString(context, "name", "host");
                    int tail = QueryInt(context, "tail", 400);
                    Write(context, 200, _supervisor.LogsJson(name, tail));
                    return;
                }
                if (method == "POST" && path == "/v1/command")
                {
                    string body;
                    using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                        body = reader.ReadToEnd();
                    JsonObject request = Json.TryParseObject(body);
                    if (request == null)
                    {
                        Write(context, 400, Error("geçersiz JSON"));
                        return;
                    }
                    JsonObject result = _supervisor.Command(request);
                    Write(context, 200, result);
                    return;
                }

                Write(context, 404, Error("bulunamadı"));
            }
            catch (Exception ex)
            {
                try { Write(context, 500, Error(ex.Message)); } catch { }
            }
        }

        private static JsonObject Error(string message)
        {
            var json = new JsonObject();
            json["ok"] = false;
            json["error"] = message;
            return json;
        }

        private static string QueryString(HttpListenerContext context, string key, string fallback)
        {
            string value = context.Request.QueryString[key];
            return string.IsNullOrEmpty(value) ? fallback : value;
        }

        private static int QueryInt(HttpListenerContext context, string key, int fallback)
        {
            int value;
            if (int.TryParse(context.Request.QueryString[key], out value)) return value;
            return fallback;
        }

        private static void Write(HttpListenerContext context, int status, object body)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(Json.Serialize(body, false));
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.AddHeader("Cache-Control", "no-store");
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.OutputStream.Close();
        }
    }
}

