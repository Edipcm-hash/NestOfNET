using System;
using System.Collections.Generic;
using System.Globalization;

namespace NestOfNET.Engine
{
    /// <summary>
    /// Small endpoint memory: per network, remember which WARP endpoints actually completed
    /// a handshake and their smoothed latency. It is deliberately a cache, not a guarantee:
    /// every explicit WARP connect still probes before it trusts an endpoint; auto mode may
    /// skip a known-blocked WARP path for a short period so it can reach DPI immediately.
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
        private static readonly TimeSpan BlockTtl = TimeSpan.FromMinutes(20);
        private static List<EndpointMemory> _list;
        private static bool _loaded;
        private static string _blockedNetwork = "";
        private static DateTime _blockedAt = DateTime.MinValue;

        public static List<EndpointMemory> Load()
        {
            lock (Gate)
            {
                EnsureLoadedLocked();
                return new List<EndpointMemory>(_list);
            }
        }

        private static void EnsureLoadedLocked()
        {
            if (_loaded) return;
            _loaded = true;
            _list = new List<EndpointMemory>();
            try
            {
                JsonObject json = Json.ReadFile(Paths.EndpointsPath);
                if (json == null) return;
                _blockedNetwork = json.GetString("warpBlockedNetwork", "");
                string blocked = json.GetString("warpBlockedAt", "");
                DateTime parsed;
                if (DateTime.TryParseExact(blocked, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out parsed)) _blockedAt = parsed;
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
                    if (memory.Address.Length > 0 && memory.Port > 0) _list.Add(memory);
                }
            }
            catch { }
        }

        /// <summary>
        /// Auto mode uses this to avoid paying the full WARP probe timeout on a network where
        /// every recent endpoint probe failed. Manual WARP still probes and can clear it.
        /// </summary>
        public static bool WarpKnownBlocked(string network, out string detail)
        {
            lock (Gate)
            {
                EnsureLoadedLocked();
                detail = "";
                if (_blockedAt == DateTime.MinValue) return false;
                if (!string.Equals(_blockedNetwork, network ?? "", StringComparison.OrdinalIgnoreCase)) return false;
                TimeSpan age = DateTime.Now - _blockedAt;
                if (age < TimeSpan.Zero || age > BlockTtl) return false;
                detail = "WARP bu ağda " + (int)age.TotalMinutes + " dk önce başarısız oldu";
                return true;
            }
        }

        public static void ClearWarpBlock()
        {
            lock (Gate)
            {
                _blockedNetwork = "";
                _blockedAt = DateTime.MinValue;
                PersistLocked();
            }
        }

        public static void Record(string network, List<EndpointProbe> probes)
        {
            if (probes == null || probes.Count == 0) return;
            lock (Gate)
            {
                EnsureLoadedLocked();
                string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                bool anyOk = false;
                foreach (EndpointProbe probe in probes)
                {
                    if (probe.Ok) anyOk = true;
                    EndpointMemory memory = _list.Find(delegate(EndpointMemory m)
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
                        _list.Add(memory);
                    }
                    if (probe.Ok)
                    {
                        memory.Successes++;
                        memory.EwmaMs = memory.EwmaMs < 0 ? probe.Ms : (memory.EwmaMs * 0.7 + probe.Ms * 0.3);
                        memory.LastSeen = now;
                    }
                    else memory.Failures++;
                }
                if (anyOk)
                {
                    _blockedNetwork = "";
                    _blockedAt = DateTime.MinValue;
                }
                else
                {
                    _blockedNetwork = network ?? "";
                    _blockedAt = DateTime.Now;
                }
                PersistLocked();
            }
        }

        private static void PersistLocked()
        {
            var json = new JsonObject();
            json["warpBlockedNetwork"] = _blockedNetwork;
            json["warpBlockedAt"] = _blockedAt == DateTime.MinValue ? "" :
                _blockedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            var rows = new List<object>();
            foreach (EndpointMemory memory in _list)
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

        public static JsonObject SnapshotJson()
        {
            var json = new JsonObject();
            List<EndpointMemory> list = Load();
            var rows = new List<object>();
            foreach (EndpointMemory memory in list)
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
            lock (Gate)
            {
                json["warpBlocked"] = _blockedAt != DateTime.MinValue &&
                    (DateTime.Now - _blockedAt) >= TimeSpan.Zero && (DateTime.Now - _blockedAt) <= BlockTtl;
                json["warpBlockedNetwork"] = _blockedNetwork;
            }
            return json;
        }
    }
}
