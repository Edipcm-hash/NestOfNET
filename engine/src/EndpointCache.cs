using System;
using System.Collections.Generic;
using System.Globalization;

namespace NestOfNET.Engine
{
    /// <summary>
    /// Small endpoint memory: per network, remember which WARP endpoints actually completed
    /// a handshake and their smoothed latency. It is deliberately a cache, not a guarantee:
    /// every connect still probes before it trusts an endpoint.
    /// </summary>
    internal sealed class EndpointMemory
    {
        public string Network = "";
        public string Address = "";
        public int Port;
        public double EwmaMs = -1;
        public int Successes;
        public int Failures;
        public string LastSeen = "";

        public double Score { get { return EwmaMs < 0 ? 99999 : EwmaMs - Math.Min(20, Successes * 2); } }
    }

    internal static class EndpointCache
    {
        private static readonly object Gate = new object();

        public static List<EndpointMemory> Load()
        {
            var list = new List<EndpointMemory>();
            try
            {
                JsonObject json = Json.ReadFile(Paths.EndpointsPath);
                if (json == null) return list;
                foreach (object item in json.GetArray("endpoints"))
                {
                    JsonObject row = item as JsonObject;
                    if (row == null) continue;
                    var memory = new EndpointMemory();
                    memory.Network = row.GetString("network", "");
                    memory.Address = row.GetString("address", "");
                    memory.Port = row.GetInt("port", 0);
                    memory.EwmaMs = row.GetDouble("ewmaMs", -1);
                    memory.Successes = row.GetInt("successes", 0);
                    memory.Failures = row.GetInt("failures", 0);
                    memory.LastSeen = row.GetString("lastSeen", "");
                    if (memory.Address.Length > 0 && memory.Port > 0) list.Add(memory);
                }
            }
            catch { }
            return list;
        }

        public static void Record(string network, List<EndpointProbe> probes)
        {
            if (probes == null || probes.Count == 0) return;
            lock (Gate)
            {
                List<EndpointMemory> list = Load();
                string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                foreach (EndpointProbe probe in probes)
                {
                    EndpointMemory memory = list.Find(delegate(EndpointMemory m)
                    {
                        return m.Port == probe.Port && string.Equals(m.Address, probe.Address, StringComparison.OrdinalIgnoreCase) &&
                               string.Equals(m.Network, network ?? "", StringComparison.OrdinalIgnoreCase);
                    });
                    if (memory == null)
                    {
                        memory = new EndpointMemory();
                        memory.Network = network ?? "";
                        memory.Address = probe.Address;
                        memory.Port = probe.Port;
                        list.Add(memory);
                    }
                    if (probe.Ok)
                    {
                        memory.Successes++;
                        memory.EwmaMs = memory.EwmaMs < 0 ? probe.Ms : (memory.EwmaMs * 0.7 + probe.Ms * 0.3);
                        memory.LastSeen = now;
                    }
                    else memory.Failures++;
                }
                var json = new JsonObject();
                var rows = new List<object>();
                foreach (EndpointMemory memory in list)
                {
                    if (memory.Successes == 0 && memory.Failures < 4) continue;
                    var row = new JsonObject();
                    row["network"] = memory.Network;
                    row["address"] = memory.Address;
                    row["port"] = memory.Port;
                    row["ewmaMs"] = Math.Round(memory.EwmaMs, 1);
                    row["successes"] = memory.Successes;
                    row["failures"] = memory.Failures;
                    row["lastSeen"] = memory.LastSeen;
                    rows.Add(row);
                }
                json["endpoints"] = rows;
                try { Json.WriteFile(Paths.EndpointsPath, json); } catch { }
            }
        }

        public static JsonObject SnapshotJson()
        {
            var json = new JsonObject();
            var rows = new List<object>();
            foreach (EndpointMemory memory in Load())
            {
                var row = new JsonObject();
                row["network"] = memory.Network;
                row["address"] = memory.Address;
                row["port"] = memory.Port;
                row["ewmaMs"] = Math.Round(memory.EwmaMs, 1);
                row["successes"] = memory.Successes;
                row["failures"] = memory.Failures;
                row["score"] = Math.Round(memory.Score, 1);
                rows.Add(row);
            }
            json["endpoints"] = rows;
            json["network"] = NetworkInfo.Ssid();
            return json;
        }
    }
}

