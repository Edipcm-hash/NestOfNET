using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NestOfNET.Engine
{
    internal sealed class WebResult
    {
        public bool Ok;
        public int Status;
        public string Body = "";
        public string Error = "";
        public long Ms = -1;
    }

    internal static class Web
    {
        private static readonly HttpClient Client = CreateClient();

        private static HttpClient CreateClient()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                ServicePointManager.Expect100Continue = false;
            }
            catch { }
            var handler = new HttpClientHandler();
            handler.UseProxy = false;
            handler.AllowAutoRedirect = true;
            handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            var client = new HttpClient(handler);
            client.Timeout = TimeSpan.FromSeconds(60);
            try { client.DefaultRequestHeaders.UserAgent.ParseAdd("NestOfNET/1.0"); } catch { }
            return client;
        }

        public static WebResult Get(string url, int timeoutSec, Dictionary<string, string> headers)
        {
            return Execute(HttpMethod.Get, url, null, timeoutSec, headers);
        }

        public static WebResult Get(string url, int timeoutSec)
        {
            return Execute(HttpMethod.Get, url, null, timeoutSec, null);
        }

        public static WebResult PostJson(string url, string json, Dictionary<string, string> headers, int timeoutSec)
        {
            return Execute(HttpMethod.Post, url, json, timeoutSec, headers);
        }

        private static WebResult Execute(HttpMethod method, string url, string body, int timeoutSec, Dictionary<string, string> headers)
        {
            var result = new WebResult();
            var watch = Stopwatch.StartNew();
            try
            {
                using (var request = new HttpRequestMessage(method, url))
                {
                    if (body != null)
                        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    if (headers != null)
                    {
                        foreach (var pair in headers)
                        {
                            if (pair.Key.StartsWith("Content", StringComparison.OrdinalIgnoreCase)) continue;
                            try { request.Headers.TryAddWithoutValidation(pair.Key, pair.Value); } catch { }
                        }
                    }
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(2, timeoutSec))))
                    using (HttpResponseMessage response = Client.SendAsync(request, cts.Token).GetAwaiter().GetResult())
                    {
                        result.Status = (int)response.StatusCode;
                        result.Body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        result.Ok = response.IsSuccessStatusCode;
                        if (!result.Ok) result.Error = "HTTP " + result.Status;
                    }
                }
            }
            catch (TaskCanceledException)
            {
                result.Error = "zaman aşımı";
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            watch.Stop();
            result.Ms = watch.ElapsedMilliseconds;
            return result;
        }

        public static JsonObject JsonGet(string url, int timeoutSec)
        {
            WebResult result = Get(url, timeoutSec);
            if (!result.Ok) return null;
            return Json.TryParseObject(result.Body);
        }

        public static string GetPublicIp(int timeoutSec)
        {
            string[] endpoints = new string[]
            {
                "https://api.ipify.org?format=json",
                "https://ipwho.is/",
                "https://ifconfig.me/ip"
            };
            foreach (string endpoint in endpoints)
            {
                WebResult result = Get(endpoint, timeoutSec);
                if (!result.Ok) continue;
                string body = result.Body.Trim();
                if (body.StartsWith("{"))
                {
                    JsonObject json = Json.TryParseObject(body);
                    if (json != null)
                    {
                        string ip = json.GetString("ip", "");
                        if (string.IsNullOrEmpty(ip)) ip = json.GetString("query", "");
                        if (!string.IsNullOrEmpty(ip)) return ip;
                    }
                }
                else if (body.Length > 0 && body.Length < 64 && !body.Contains("<"))
                {
                    return body;
                }
            }
            return "";
        }

        /// <summary>ASN / ISP lookup for the exit IP (works both direct and tunneled).</summary>
        public static JsonObject GetProvider(int timeoutSec)
        {
            WebResult result = Get("https://ipwho.is/", timeoutSec);
            if (!result.Ok) return null;
            JsonObject json = Json.TryParseObject(result.Body);
            if (json == null || !json.GetBool("success", true)) return null;
            JsonObject connection = json.GetObject("connection");
            var provider = new JsonObject();
            provider["ip"] = json.GetString("ip", "");
            provider["country"] = json.GetString("country_code", "");
            provider["city"] = json.GetString("city", "");
            provider["asn"] = connection != null ? connection.GetString("asn", "") : "";
            provider["name"] = connection != null ? connection.GetString("isp", "") : "";
            provider["org"] = connection != null ? connection.GetString("org", "") : "";
            return provider;
        }

        public static int DiscordLatency(int timeoutSec)
        {
            var watch = Stopwatch.StartNew();
            WebResult result = Get("https://discord.com/api/v9/gateway", timeoutSec);
            watch.Stop();
            if (!result.Ok) return -1;
            if (result.Body.IndexOf("gateway", StringComparison.OrdinalIgnoreCase) < 0) return -1;
            return (int)watch.ElapsedMilliseconds;
        }

        /// <summary>HTTP GET through the local diagnostic proxy (sing-box mixed or frag).</summary>
        public static WebResult GetViaProxy(string url, int proxyPort, int timeoutSec)
        {
            var result = new WebResult();
            var watch = Stopwatch.StartNew();
            try
            {
                var handler = new HttpClientHandler();
                handler.UseProxy = true;
                handler.Proxy = new WebProxy("http://127.0.0.1:" + proxyPort);
                handler.AllowAutoRedirect = true;
                using (var client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromSeconds(Math.Max(2, timeoutSec));
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(2, timeoutSec))))
                    using (HttpResponseMessage response = client.GetAsync(url, cts.Token).GetAwaiter().GetResult())
                    {
                        result.Status = (int)response.StatusCode;
                        result.Body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        result.Ok = response.IsSuccessStatusCode;
                        if (!result.Ok) result.Error = "HTTP " + result.Status;
                    }
                }
            }
            catch (Exception ex) { result.Error = ex.Message; }
            watch.Stop();
            result.Ms = watch.ElapsedMilliseconds;
            return result;
        }

        /// <summary>
        /// Hard-bounded variant: on this line a blackholed WireGuard endpoint can keep
        /// an HttpClient request open far longer than its Timeout, so the caller gets a
        /// result at a fixed wall-clock deadline no matter what the socket does.
        /// </summary>
        /// <summary>
        /// Fully bounded proxy probe through the bundled Windows curl.exe. A blackholed
        /// WARP endpoint can keep a managed HttpClient request open, but curl's
        /// --max-time is enforced by the OS process and the parent can kill it.
        /// </summary>
        public static WebResult CurlViaProxy(string url, int proxyPort, int timeoutSec)
        {
            var result = new WebResult();
            var watch = Stopwatch.StartNew();
            string bodyFile = Path.Combine(Path.GetTempPath(), "nest-curl-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
            Process process = null;
            try
            {
                int limit = Math.Max(2, timeoutSec);
                string arguments = "-sS --max-time " + limit + " -x http://127.0.0.1:" + proxyPort +
                                   " -o " + Shell.Quote(bodyFile) + " " + url;
                var info = new ProcessStartInfo("curl.exe", arguments);
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = false;
                info.RedirectStandardError = false;
                process = Process.Start(info);
                var wait = Stopwatch.StartNew();
                while (process != null && !process.HasExited && wait.ElapsedMilliseconds < (limit + 2) * 1000)
                    Thread.Sleep(40);
                if (process != null && !process.HasExited)
                {
                    try { process.Kill(); } catch { }
                    var kill = Stopwatch.StartNew();
                    while (!process.HasExited && kill.ElapsedMilliseconds < 1500) Thread.Sleep(40);
                    result.Error = "zaman aşımı";
                }
                else if (process != null)
                {
                    result.Ok = process.ExitCode == 0;
                    if (!result.Ok) result.Error = "curl " + process.ExitCode;
                }
                if (File.Exists(bodyFile)) result.Body = File.ReadAllText(bodyFile);
            }
            catch (Exception ex) { result.Error = ex.Message; }
            finally
            {
                try { if (process != null) process.Dispose(); } catch { }
                try { if (File.Exists(bodyFile)) File.Delete(bodyFile); } catch { }
            }
            watch.Stop();
            result.Ms = watch.ElapsedMilliseconds;
            if (result.Ok && string.IsNullOrEmpty(result.Body)) result.Ok = false;
            if (!result.Ok && string.IsNullOrEmpty(result.Error)) result.Error = "yanıt yok";
            return result;
        }

        public static WebResult GetViaProxyBounded(string url, int proxyPort, int timeoutSec)
        {
            return CurlViaProxy(url, proxyPort, timeoutSec);
        }
        public static string GetPublicIpViaProxy(int proxyPort, int timeoutSec)
        {
            WebResult result = GetViaProxyBounded("https://ipwho.is/", proxyPort, timeoutSec);
            if (!result.Ok) return "";
            JsonObject json = Json.TryParseObject(result.Body);
            if (json == null) return "";
            return json.GetString("ip", "");
        }

        public static JsonObject GetProviderViaProxy(int proxyPort, int timeoutSec)
        {
            WebResult result = GetViaProxyBounded("https://ipwho.is/", proxyPort, timeoutSec);
            if (!result.Ok) return null;
            JsonObject json = Json.TryParseObject(result.Body);
            if (json == null || !json.GetBool("success", true)) return null;
            JsonObject connection = json.GetObject("connection");
            var provider = new JsonObject();
            provider["ip"] = json.GetString("ip", "");
            provider["country"] = json.GetString("country_code", "");
            provider["city"] = json.GetString("city", "");
            provider["asn"] = connection != null ? connection.GetString("asn", "") : "";
            provider["name"] = connection != null ? connection.GetString("isp", "") : "";
            provider["org"] = connection != null ? connection.GetString("org", "") : "";
            return provider;
        }
    }

    internal static class Network
    {
        public static bool TcpOpen(string host, int port, int timeoutMs)
        {
            try
            {
                using (var client = new TcpClient())
                {
                    IAsyncResult result = client.BeginConnect(host, port, null, null);
                    if (!result.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                    client.EndConnect(result);
                    return true;
                }
            }
            catch { return false; }
        }

        public static int FreeTcpPort(int preferred)
        {
            if (preferred > 0)
            {
                try
                {
                    var listener = new TcpListener(IPAddress.Loopback, preferred);
                    listener.Start();
                    listener.Stop();
                    return preferred;
                }
                catch { }
            }
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        public static bool HasIpv6()
        {
            try
            {
                foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                    if (adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation address in adapter.GetIPProperties().UnicastAddresses)
                    {
                        if (address.Address.AddressFamily == AddressFamily.InterNetworkV6 &&
                            !address.Address.IsIPv6LinkLocal && !address.Address.IsIPv6SiteLocal &&
                            address.Address.ToString() != "::1")
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static NetworkInterface FindTun(string name)
        {
            try
            {
                foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (string.Equals(adapter.Name, name, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(adapter.Description, name, StringComparison.OrdinalIgnoreCase))
                        return adapter;
                }
            }
            catch { }
            return null;
        }

        public static bool TunPresent(string name)
        {
            NetworkInterface adapter = FindTun(name);
            return adapter != null && adapter.OperationalStatus == OperationalStatus.Up;
        }

        public static long[] TunBytes(string name)
        {
            try
            {
                NetworkInterface adapter = FindTun(name);
                if (adapter == null) return new long[] { 0, 0 };
                IPv4InterfaceStatistics stats = adapter.GetIPv4Statistics();
                return new long[] { stats.BytesReceived, stats.BytesSent };
            }
            catch { return new long[] { 0, 0 }; }
        }

        /// <summary>One adapter lookup for both presence and counters (status hot path).</summary>
        public static bool TunSnapshot(string name, out long rx, out long tx)
        {
            rx = 0;
            tx = 0;
            try
            {
                NetworkInterface adapter = FindTun(name);
                if (adapter == null) return false;
                IPv4InterfaceStatistics stats = adapter.GetIPv4Statistics();
                rx = stats.BytesReceived;
                tx = stats.BytesSent;
                return adapter.OperationalStatus == OperationalStatus.Up;
            }
            catch { return false; }
        }

        public static bool WaitForTun(string name, int timeoutMs)
        {
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                if (TunPresent(name)) return true;
                Thread.Sleep(200);
            }
            return false;
        }

        public static bool WaitForTcp(string host, int port, int timeoutMs)
        {
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                if (TcpOpen(host, port, 250)) return true;
                Thread.Sleep(100);
            }
            return false;
        }

        public static string ReadHeaderBlock(Stream stream, int maxBytes)
        {
            var builder = new StringBuilder();
            byte[] one = new byte[1];
            int total = 0;
            while (total < maxBytes)
            {
                int read = stream.Read(one, 0, 1);
                if (read <= 0) break;
                builder.Append((char)one[0]);
                total++;
                if (builder.Length >= 4 && builder.ToString(builder.Length - 4, 4) == "\r\n\r\n") break;
            }
            return builder.ToString();
        }

        internal sealed class TlsProbeResult
        {
            public bool Ok;
            public int Ms = -1;
            public string Detail = "";
            public string Kind = "";
        }

        /// <summary>
        /// Fully bounded HTTPS probe: TCP (+ optional CONNECT), TLS handshake, one GET.
        /// Used for endpoint selection, DPI proxy validation and health checks.
        /// </summary>
        public static TlsProbeResult TlsProbe(string hostName, string path, string proxyHost, int proxyPort, int timeoutSec)
        {
            var result = new TlsProbeResult();
            var watch = Stopwatch.StartNew();
            TcpClient client = null;
            SslStream ssl = null;
            try
            {
                client = new TcpClient();
                client.NoDelay = true;
                string connectHost = string.IsNullOrEmpty(proxyHost) ? hostName : proxyHost;
                int connectPort = string.IsNullOrEmpty(proxyHost) ? 443 : proxyPort;
                IAsyncResult async = client.BeginConnect(connectHost, connectPort, null, null);
                if (!async.AsyncWaitHandle.WaitOne(timeoutSec * 1000))
                {
                    result.Kind = "timeout";
                    result.Detail = "bağlantı zaman aşımı";
                    return result;
                }
                client.EndConnect(async);
                client.ReceiveTimeout = timeoutSec * 1000;
                client.SendTimeout = timeoutSec * 1000;
                NetworkStream stream = client.GetStream();
                stream.ReadTimeout = timeoutSec * 1000;
                stream.WriteTimeout = timeoutSec * 1000;

                if (!string.IsNullOrEmpty(proxyHost))
                {
                    string request = "CONNECT " + hostName + ":443 HTTP/1.1\r\nHost: " + hostName +
                                     ":443\r\nProxy-Connection: keep-alive\r\n\r\n";
                    byte[] bytes = Encoding.ASCII.GetBytes(request);
                    stream.Write(bytes, 0, bytes.Length);
                    string header = ReadHeaderBlock(stream, 8192);
                    if (header.IndexOf(" 200", StringComparison.Ordinal) < 0)
                    {
                        string line = header.Split('\r')[0];
                        result.Kind = "proxy";
                        result.Detail = "proxy: " + line;
                        return result;
                    }
                }

                ssl = new SslStream(stream, false, delegate(object sender, System.Security.Cryptography.X509Certificates.X509Certificate certificate,
                    System.Security.Cryptography.X509Certificates.X509Chain chain, SslPolicyErrors errors)
                {
                    return errors == SslPolicyErrors.None;
                });
                ssl.AuthenticateAsClient(hostName);
                string get = "GET " + path + " HTTP/1.1\r\nHost: " + hostName +
                             "\r\nUser-Agent: NestOfNET/1.0\r\nAccept: */*\r\nConnection: close\r\n\r\n";
                byte[] payload = Encoding.ASCII.GetBytes(get);
                ssl.Write(payload, 0, payload.Length);
                ssl.Flush();

                byte[] buffer = new byte[4096];
                int read = ssl.Read(buffer, 0, buffer.Length);
                watch.Stop();
                if (read <= 0)
                {
                    result.Kind = "io";
                    result.Detail = "yanıt yok";
                    return result;
                }
                string text = Encoding.ASCII.GetString(buffer, 0, read);
                result.Ms = (int)watch.ElapsedMilliseconds;
                result.Ok = text.IndexOf("200", StringComparison.Ordinal) >= 0 ||
                            text.IndexOf("HTTP/1.", StringComparison.Ordinal) >= 0;
                result.Detail = result.Ok ? "TLS + HTTP OK" : "HTTP yanıtı beklenmedik";
                if (!result.Ok) result.Kind = "http";
                return result;
            }
            catch (AuthenticationException ex)
            {
                result.Kind = "tls";
                result.Detail = "TLS reddedildi: " + ex.Message;
            }
            catch (SocketException ex)
            {
                result.Kind = "socket";
                result.Detail = "soket: " + ex.Message;
            }
            catch (IOException ex)
            {
                result.Kind = "io";
                result.Detail = "bağlantı kesildi: " + ex.Message;
            }
            catch (Exception ex)
            {
                result.Kind = "error";
                result.Detail = ex.Message;
            }
            finally
            {
                watch.Stop();
                if (ssl != null) { try { ssl.Dispose(); } catch { } }
                if (client != null) { try { client.Close(); } catch { } }
            }
            return result;
        }

        public static JsonObject StunTest(string server, int port, int timeoutMs)
        {
            var result = new JsonObject();
            result["ok"] = false;
            result["ms"] = -1;
            result["detail"] = "";
            var watch = Stopwatch.StartNew();
            try
            {
                using (var udp = new UdpClient())
                {
                    udp.Client.ReceiveTimeout = timeoutMs;
                    IPAddress[] addresses = Dns.GetHostAddresses(server);
                    IPAddress target = null;
                    foreach (IPAddress address in addresses)
                    {
                        if (address.AddressFamily == AddressFamily.InterNetwork) { target = address; break; }
                    }
                    if (target == null) throw new Exception("adres yok");
                    byte[] transaction = X25519.RandomBytes(12);
                    byte[] request = new byte[20];
                    request[0] = 0x00; request[1] = 0x01; // binding request
                    request[2] = 0x00; request[3] = 0x00; // length
                    request[4] = 0x21; request[5] = 0x12; request[6] = 0xA4; request[7] = 0x42;
                    Array.Copy(transaction, 0, request, 8, 12);
                    udp.Send(request, request.Length, new IPEndPoint(target, port));
                    var remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] response = udp.Receive(ref remote);
                    watch.Stop();
                    bool success = response.Length >= 20 && response[0] == 0x01 && response[1] == 0x01;
                    result["ok"] = success;
                    result["ms"] = (int)watch.ElapsedMilliseconds;
                    result["detail"] = success ? "STUN yanıtı alındı" : "beklenmeyen STUN yanıtı";
                }
            }
            catch (Exception ex)
            {
                watch.Stop();
                result["ms"] = (int)watch.ElapsedMilliseconds;
                result["detail"] = ex.Message;
            }
            return result;
        }
    }
}
