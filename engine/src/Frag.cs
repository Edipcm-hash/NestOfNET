using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace NestOfNET.Engine
{
    /// <summary>
    /// Local HTTP CONNECT proxy that splits the TLS ClientHello across TCP writes
    /// (and, in tlsrec mode, across TLS records) so an SNI-based DPI cannot match
    /// the hostname in a single segment. No third-party code, no driver.
    /// </summary>
    internal static class FragProxy
    {
        private static string _logPath;
        private static int _delayMs = 2;
        private static string _mode = "tlsrec";
        private static string _dohServer = "1.1.1.1";
        private static bool _useDoh = true;
        private static TcpListener _listener;
        private static volatile bool _running;

        public static bool IsRunning { get { return _running; } }

        public static void Run(int port, string logPath, string mode, int delayMs)
        {
            _logPath = logPath;
            _mode = string.IsNullOrEmpty(mode) ? "tlsrec" : mode;
            _delayMs = delayMs < 0 ? 2 : delayMs;

            RotateLog();
            Log("parçalayıcı 127.0.0.1:" + port + " mod=" + _mode + " gecikme=" + _delayMs + "ms");
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start(128);
            _running = true;
            while (true)
            {
                TcpClient client = null;
                try { client = _listener.AcceptTcpClient(); }
                catch (Exception ex) { Log("kabul hatası: " + ex.Message); continue; }
                var thread = new Thread(HandleClient);
                thread.IsBackground = true;
                thread.Start(client);
            }
        }

        public static void Stop()
        {
            _running = false;
            try { if (_listener != null) _listener.Stop(); } catch { }
        }

        private static void RotateLog()
        {
            if (string.IsNullOrEmpty(_logPath)) return;
            try
            {
                var info = new FileInfo(_logPath);
                if (info.Exists && info.Length > 5 * 1024 * 1024)
                {
                    string old = _logPath + ".old";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(_logPath, old);
                }
            }
            catch { }
        }

        private static void Log(string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message;
            if (string.IsNullOrEmpty(_logPath)) return;
            try { File.AppendAllText(_logPath, line + Environment.NewLine); } catch { }
        }

        private static void HandleClient(object state)
        {
            TcpClient client = (TcpClient)state;
            TcpClient remote = null;
            try
            {
                client.NoDelay = true;
                client.ReceiveTimeout = 30000;
                client.SendTimeout = 30000;
                NetworkStream clientStream = client.GetStream();

                string header = ReadHeader(clientStream);
                if (header == null) { client.Close(); return; }

                string[] parts = header.Split(' ');
                if (parts.Length < 2 || !parts[0].Equals("CONNECT", StringComparison.OrdinalIgnoreCase))
                {
                    WriteAll(clientStream, Encoding.ASCII.GetBytes("HTTP/1.1 405 Method Not Allowed\r\nConnection: close\r\n\r\n"));
                    client.Close();
                    return;
                }

                string host;
                int port;
                if (!SplitHostPort(parts[1], out host, out port))
                {
                    WriteAll(clientStream, Encoding.ASCII.GetBytes("HTTP/1.1 400 Bad Request\r\nConnection: close\r\n\r\n"));
                    client.Close();
                    return;
                }

                IPAddress address = Resolve(host);
                if (address == null)
                {
                    Log("CONNECT " + host + ":" + port + " -> çözümlenemedi");
                    WriteAll(clientStream, Encoding.ASCII.GetBytes("HTTP/1.1 502 Bad Gateway\r\nConnection: close\r\n\r\n"));
                    client.Close();
                    return;
                }

                remote = new TcpClient(address.AddressFamily);
                remote.NoDelay = true;
                remote.ReceiveTimeout = 30000;
                remote.SendTimeout = 30000;
                IAsyncResult ar = remote.BeginConnect(address, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(8000))
                {
                    Log("CONNECT " + host + ":" + port + " -> zaman aşımı");
                    WriteAll(clientStream, Encoding.ASCII.GetBytes("HTTP/1.1 504 Gateway Timeout\r\nConnection: close\r\n\r\n"));
                    client.Close();
                    return;
                }
                remote.EndConnect(ar);
                WriteAll(clientStream, Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n"));

                NetworkStream remoteStream = remote.GetStream();
                byte[] first = ReadFirstRecord(clientStream);
                if (first != null && first.Length > 0)
                {
                    Log("CONNECT " + host + ":" + port + " -> " + address + " ilk=" + first.Length + "B");
                    SendFragmented(remoteStream, first);
                }
                Relay(client, remote);
            }
            catch (Exception ex)
            {
                Log("bağlantı hatası: " + ex.Message);
                try { client.Close(); } catch { }
                if (remote != null) { try { remote.Close(); } catch { } }
            }
        }

        private static void Relay(TcpClient client, TcpClient remote)
        {
            var up = new Thread(delegate() { Pump(client, remote); });
            up.IsBackground = true;
            up.Start();
            Pump(remote, client);
        }

        private static void Pump(TcpClient from, TcpClient to)
        {
            byte[] buffer = new byte[32768];
            try
            {
                NetworkStream input = from.GetStream();
                NetworkStream output = to.GetStream();
                while (true)
                {
                    int read = input.Read(buffer, 0, buffer.Length);
                    if (read <= 0) break;
                    output.Write(buffer, 0, read);
                }
            }
            catch { }
            finally
            {
                try { from.Close(); } catch { }
                try { to.Close(); } catch { }
            }
        }

        private static string ReadHeader(NetworkStream stream)
        {
            var builder = new StringBuilder();
            byte[] one = new byte[1];
            int total = 0;
            while (total < 8192)
            {
                int read = stream.Read(one, 0, 1);
                if (read <= 0) return null;
                builder.Append((char)one[0]);
                total++;
                if (builder.Length >= 4 && builder.ToString(builder.Length - 4, 4) == "\r\n\r\n") return builder.ToString();
            }
            return null;
        }

        public static bool SplitHostPort(string value, out string host, out int port)
        {
            host = null;
            port = 443;
            if (string.IsNullOrEmpty(value)) return false;
            if (value[0] == '[')
            {
                int close = value.IndexOf(']');
                if (close < 0) return false;
                host = value.Substring(1, close - 1);
                if (close + 1 < value.Length && value[close + 1] == ':')
                    return int.TryParse(value.Substring(close + 2), out port);
                return true;
            }
            int colon = value.LastIndexOf(':');
            if (colon < 0) { host = value; return true; }
            host = value.Substring(0, colon);
            return int.TryParse(value.Substring(colon + 1), out port);
        }

        private static IPAddress Resolve(string host)
        {
            IPAddress parsed;
            if (IPAddress.TryParse(host, out parsed)) return parsed;
            if (_useDoh)
            {
                IPAddress viaDoh = ResolveViaDoh(host);
                if (viaDoh != null) return viaDoh;
            }
            try
            {
                IPAddress[] all = Dns.GetHostAddresses(host);
                foreach (IPAddress candidate in all)
                {
                    if (candidate.AddressFamily == AddressFamily.InterNetwork) return candidate;
                }
                if (all.Length > 0) return all[0];
            }
            catch { }
            return null;
        }

        private static IPAddress ResolveViaDoh(string host)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                string url = "https://" + _dohServer + "/dns-query?name=" + Uri.EscapeDataString(host) + "&type=A";
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Accept = "application/dns-json";
                request.Proxy = null;
                request.Timeout = 5000;
                request.ReadWriteTimeout = 5000;
                request.UserAgent = "NestOfNET-frag";
                using (WebResponse response = request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream))
                {
                    string json = reader.ReadToEnd();
                    MatchCollection matches = Regex.Matches(json, "\"data\"\\s*:\\s*\"([0-9]{1,3}(?:\\.[0-9]{1,3}){3})\"");
                    foreach (Match match in matches)
                    {
                        IPAddress candidate;
                        if (IPAddress.TryParse(match.Groups[1].Value, out candidate) &&
                            candidate.AddressFamily == AddressFamily.InterNetwork)
                            return candidate;
                    }
                }
            }
            catch (Exception ex)
            {
                Log("DoH çözümlemesi başarısız (" + host + "): " + ex.Message);
            }
            return null;
        }

        private static byte[] ReadFirstRecord(NetworkStream stream)
        {
            byte[] header = new byte[5];
            int got = ReadExact(stream, header, 0, 5);
            if (got <= 0) return null;
            if (got < 5) return Slice(header, 0, got);
            if (header[0] != 0x16 || header[1] != 0x03) return header;
            int length = (header[3] << 8) | header[4];
            if (length < 4 || length > 65535) return header;
            byte[] body = new byte[length];
            int bodyGot = ReadExact(stream, body, 0, length);
            byte[] record = new byte[5 + bodyGot];
            Array.Copy(header, 0, record, 0, 5);
            Array.Copy(body, 0, record, 5, bodyGot);
            return record;
        }

        private static int ReadExact(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, offset + total, count - total);
                if (read <= 0) break;
                total += read;
            }
            return total;
        }

        private static byte[] Slice(byte[] source, int offset, int count)
        {
            byte[] result = new byte[count];
            Array.Copy(source, offset, result, 0, count);
            return result;
        }

        private static string JoinSizes(List<byte[]> records)
        {
            var builder = new StringBuilder();
            for (int i = 0; i < records.Count; i++)
            {
                if (i > 0) builder.Append('+');
                builder.Append(records[i].Length);
            }
            return builder.ToString();
        }

        private static void SendFragmented(NetworkStream stream, byte[] payload)
        {
            if (_mode.StartsWith("tlsrec", StringComparison.Ordinal))
            {
                List<byte[]> records = RewriteClientHello(payload, _mode == "tlsrec3" ? 3 : 2);
                if (records != null && records.Count > 1)
                {
                    Log("tlsrec: kayıt " + payload.Length + "B -> " + records.Count + " kayıt [" + JoinSizes(records) + "]");
                    for (int i = 0; i < records.Count; i++)
                    {
                        stream.Write(records[i], 0, records[i].Length);
                        stream.Flush();
                        if (_delayMs > 0 && i + 1 < records.Count) Thread.Sleep(_delayMs);
                    }
                    return;
                }
                int[] sni = FindSni(payload);
                Log("parça: yük=" + payload.Length + "B sni=" + (sni == null ? "yok" : (sni[0] + "," + sni[1])) + " mod=" + _mode);
            }

            List<int> cuts = ComputeCuts(payload);
            cuts.Sort();
            int previous = 0;
            for (int i = 0; i < cuts.Count; i++)
            {
                int cut = cuts[i];
                if (cut <= previous || cut >= payload.Length) continue;
                stream.Write(payload, previous, cut - previous);
                stream.Flush();
                if (_delayMs > 0) Thread.Sleep(_delayMs);
                previous = cut;
            }
            if (previous < payload.Length)
            {
                stream.Write(payload, previous, payload.Length - previous);
                stream.Flush();
            }
        }

        /// <summary>Re-emits one TLS ClientHello as 2 or 3 TLS records (RFC 8446 permits it).</summary>
        public static List<byte[]> RewriteClientHello(byte[] payload, int parts)
        {
            if (payload == null || payload.Length < 16 || payload[0] != 0x16 || payload[1] != 0x03) return null;
            int bodyLength = payload.Length - 5;
            int[] sni = FindSni(payload);
            var cuts = new List<int>();
            if (parts >= 3 && sni != null && sni[1] > 2)
            {
                cuts.Add(sni[0] - 5);
                cuts.Add(sni[0] - 5 + sni[1] / 2);
            }
            else if (sni != null && sni[1] > 2)
            {
                cuts.Add(sni[0] - 5 + sni[1] / 2);
            }
            else
            {
                cuts.Add(Math.Max(1, bodyLength / 2));
            }
            cuts.Sort();

            var records = new List<byte[]>();
            int previous = 0;
            byte minor = payload[2];
            for (int i = 0; i < cuts.Count; i++)
            {
                int cut = cuts[i];
                if (cut <= previous || cut >= bodyLength) continue;
                records.Add(BuildRecord(payload, previous, cut - previous, minor));
                previous = cut;
            }
            if (previous < bodyLength) records.Add(BuildRecord(payload, previous, bodyLength - previous, minor));
            return records.Count > 1 ? records : null;
        }

        private static byte[] BuildRecord(byte[] payload, int offset, int length, byte minor)
        {
            byte[] record = new byte[5 + length];
            record[0] = 0x16;
            record[1] = 0x03;
            record[2] = minor;
            record[3] = (byte)((length >> 8) & 0xFF);
            record[4] = (byte)(length & 0xFF);
            Array.Copy(payload, 5 + offset, record, 5, length);
            return record;
        }

        public static List<int> ComputeCuts(byte[] payload)
        {
            var cuts = new List<int>();
            int[] sni = FindSni(payload);
            switch (_mode)
            {
                case "byte": cuts.Add(1); break;
                case "record": cuts.Add(5); break;
                case "sni2":
                    if (sni != null) { cuts.Add(sni[0]); cuts.Add(sni[0] + Math.Max(1, sni[1] / 2)); }
                    else cuts.Add(5);
                    break;
                case "split4":
                    if (sni != null)
                    {
                        cuts.Add(5);
                        cuts.Add(sni[0] + Math.Max(1, sni[1] / 3));
                        cuts.Add(sni[0] + Math.Max(2, (sni[1] * 2) / 3));
                    }
                    else cuts.Add(5);
                    break;
                default:
                    if (sni != null && sni[1] > 1) cuts.Add(sni[0] + sni[1] / 2);
                    else cuts.Add(1);
                    break;
            }
            return cuts;
        }

        /// <summary>Returns {start of hostname, length} inside a TLS ClientHello, or null.</summary>
        public static int[] FindSni(byte[] b)
        {
            try
            {
                int pos = 5;
                if (b == null || b.Length < pos + 4 + 2 + 32 + 1) return null;
                if (b[pos] != 0x01) return null;
                pos += 4;
                pos += 2 + 32;
                int sessionLength = b[pos];
                pos += 1 + sessionLength;
                if (pos + 2 > b.Length) return null;
                int cipherLength = (b[pos] << 8) | b[pos + 1];
                pos += 2 + cipherLength;
                if (pos + 1 > b.Length) return null;
                int compressionLength = b[pos];
                pos += 1 + compressionLength;
                if (pos + 2 > b.Length) return null;
                int extensionsLength = (b[pos] << 8) | b[pos + 1];
                pos += 2;
                int end = Math.Min(b.Length, pos + extensionsLength);
                while (pos + 4 <= end)
                {
                    int type = (b[pos] << 8) | b[pos + 1];
                    int length = (b[pos + 2] << 8) | b[pos + 3];
                    pos += 4;
                    if (pos + length > end) return null;
                    if (type == 0)
                    {
                        int cursor = pos;
                        int listLength = (b[cursor] << 8) | b[cursor + 1];
                        cursor += 2;
                        int listEnd = Math.Min(end, cursor + listLength);
                        while (cursor + 3 <= listEnd)
                        {
                            int nameType = b[cursor];
                            int nameLength = (b[cursor + 1] << 8) | b[cursor + 2];
                            cursor += 3;
                            if (nameType == 0) return new int[] { cursor, nameLength };
                            cursor += nameLength;
                        }
                    }
                    pos += length;
                }
            }
            catch (IndexOutOfRangeException) { }
            return null;
        }

        private static void WriteAll(Stream stream, byte[] data)
        {
            stream.Write(data, 0, data.Length);
            stream.Flush();
        }
    }
}
