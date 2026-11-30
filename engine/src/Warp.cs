using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace NestOfNET.Engine
{
    internal sealed class WarpAccount
    {
        public string PrivateKey = "";
        public string PublicKey = "";
        public string AddressV4 = "";
        public string AddressV6 = "";
        public string PeerPublicKey = "";
        public string ClientId = "";
        public string DeviceId = "";
        public string AccountId = "";
        public string EndpointV4 = "";
        public string EndpointV6 = "";
        public string EndpointHost = "";
        public List<int> Reserved = new List<int>(new int[] { 0, 0, 0 });
        public List<int> Ports = new List<int>();
        public string RegisteredAt = "";
        public bool Reused;

        public bool IsComplete
        {
            get
            {
                return !string.IsNullOrEmpty(PrivateKey) && !string.IsNullOrEmpty(AddressV4) &&
                       !string.IsNullOrEmpty(PeerPublicKey);
            }
        }

        public JsonObject ToJson()
        {
            var json = new JsonObject();
            json["privateKey"] = PrivateKey;
            json["publicKey"] = PublicKey;
            json["addressV4"] = AddressV4;
            json["addressV6"] = AddressV6;
            json["peerPublicKey"] = PeerPublicKey;
            json["clientId"] = ClientId;
            json["deviceId"] = DeviceId;
            json["accountId"] = AccountId;
            json["endpointV4"] = EndpointV4;
            json["endpointV6"] = EndpointV6;
            json["endpointHost"] = EndpointHost;
            json["reserved"] = Util.ToObjectArray(Reserved.ConvertAll(delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }));
            json["ports"] = Util.ToObjectArray(Ports.ConvertAll(delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }));
            json["registeredAt"] = RegisteredAt;
            json["reused"] = Reused;
            return json;
        }

        public static WarpAccount FromJson(JsonObject json)
        {
            if (json == null) return null;
            var account = new WarpAccount();
            account.PrivateKey = json.GetString("privateKey", "");
            account.PublicKey = json.GetString("publicKey", "");
            account.AddressV4 = json.GetString("addressV4", "");
            account.AddressV6 = json.GetString("addressV6", "");
            account.PeerPublicKey = json.GetString("peerPublicKey", "");
            account.ClientId = json.GetString("clientId", "");
            account.DeviceId = json.GetString("deviceId", "");
            account.AccountId = json.GetString("accountId", "");
            account.EndpointV4 = json.GetString("endpointV4", "");
            account.EndpointV6 = json.GetString("endpointV6", "");
            account.EndpointHost = json.GetString("endpointHost", "");
            account.RegisteredAt = json.GetString("registeredAt", "");
            account.Reused = json.GetBool("reused", false);
            account.Reserved = json.GetInts("reserved");
            if (account.Reserved.Count != 3) account.Reserved = new List<int>(new int[] { 0, 0, 0 });
            account.Ports = json.GetInts("ports");
            if (!account.IsComplete) return null;
            return account;
        }

        public void Save()
        {
            Json.WriteFile(Paths.AccountPath, ToJson());
            SystemAccess.ProtectSecret(Paths.AccountPath);
        }

        public static WarpAccount Load()
        {
            return FromJson(Json.ReadFile(Paths.AccountPath));
        }
    }

    internal static class Warp
    {
        private static readonly string[] AnycastV4 = new string[]
        {
            "162.159.192.2", "162.159.192.1", "162.159.193.1", "162.159.195.1",
            "188.114.96.1", "188.114.97.1", "188.114.98.1", "188.114.99.1"
        };

        private static readonly int[] Ports = new int[] { 2408, 500, 1701, 4500 };

        public static WarpAccount EnsureAccount(bool force, bool offline)
        {
            if (!force)
            {
                WarpAccount existing = WarpAccount.Load();
                if (existing != null)
                {
                    Log.Info("WARP hesabı hazır (" + existing.AddressV4 + ")");
                    return existing;
                }
            }

            WarpAccount imported = ImportFromOldApps();
            if (imported != null)
            {
                imported.Save();
                Log.Ok("Eski uygulamadan WARP hesabı devralındı (" + imported.AddressV4 + ")");
                return imported;
            }
            if (offline)
            {
                Log.Warn("Çevrimdışı mod: WARP hesabı yok, DPI motoru kullanılacak.");
                return null;
            }

            Log.Step("Ücretsiz WARP cihazı kaydediliyor");
            WarpAccount created = Register();
            if (created == null)
            {
                Log.Warn("WARP kaydı başarısız; DPI motoruna düşülecek.");
                return null;
            }
            created.Save();
            Log.Ok("WARP cihazı kaydedildi (" + created.AddressV4 + ")");
            return created;
        }

        public static WarpAccount Register()
        {
            byte[] privateKey = X25519.RandomBytes(32);
            byte[] publicKey = X25519.PublicKey(privateKey);
            string privateBase64 = Convert.ToBase64String(privateKey);
            string publicBase64 = Convert.ToBase64String(publicKey);

            var body = new JsonObject();
            body["key"] = publicBase64;
            body["install_id"] = "";
            body["fcm_token"] = "";
            body["tos"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
            body["model"] = "PC";
            body["serial_number"] = "";
            body["locale"] = "en_US";

            var headers = new Dictionary<string, string>();
            headers["User-Agent"] = "okhttp/3.12.1";
            headers["CF-Client-Version"] = "a-6.30-3106";
            headers["Accept"] = "application/json";

            string[] versions = new string[] { "v0a5641", "v0a2158", "v0i1909" };
            foreach (string version in versions)
            {
                string url = "https://api.cloudflareclient.com/" + version + "/reg";
                WebResult result = Web.PostJson(url, Json.Serialize(body, false), headers, 45);
                if (!result.Ok)
                {
                    Log.Warn("kayıt denemesi başarısız: " + version + " -> " + result.Error);
                    continue;
                }
                try
                {
                    JsonObject response = Json.ParseObject(result.Body);
                    if (response.GetObject("config") == null) throw new FormatException("config yok");
                    WarpAccount account = FromRegistration(response, privateBase64, publicBase64);
                    if (account == null || !account.IsComplete) throw new FormatException("peer eksik");
                    return account;
                }
                catch (Exception ex)
                {
                    Log.Warn("kayıt cevabı işlenemedi: " + ex.Message);
                }
            }
            return null;
        }

        private static WarpAccount FromRegistration(JsonObject response, string privateKey, string publicKey)
        {
            JsonObject config = response.GetObject("config");
            if (config == null) return null;
            List<object> peers = config.GetArray("peers");
            if (peers.Count == 0) return null;
            JsonObject peer = peers[0] as JsonObject;
            JsonObject peerEndpoint = peer != null ? peer.GetObject("endpoint") : null;
            JsonObject addresses = config.GetObject("interface") != null ? config.GetObject("interface").GetObject("addresses") : null;

            var account = new WarpAccount();
            account.PrivateKey = privateKey;
            account.PublicKey = publicKey;
            account.AddressV4 = addresses != null ? addresses.GetString("v4", "") : "";
            account.AddressV6 = addresses != null ? addresses.GetString("v6", "") : "";
            account.PeerPublicKey = peer != null ? peer.GetString("public_key", "") : "";
            account.ClientId = config.GetString("client_id", "");
            account.DeviceId = response.GetString("id", "");
            JsonObject accountInfo = response.GetObject("account");
            account.AccountId = accountInfo != null ? accountInfo.GetString("id", "") : "";
            account.RegisteredAt = Util.Now();

            if (!string.IsNullOrEmpty(account.ClientId))
            {
                try
                {
                    byte[] decoded = Convert.FromBase64String(account.ClientId);
                    if (decoded.Length >= 3)
                        account.Reserved = new List<int>(new int[] { decoded[0], decoded[1], decoded[2] });
                }
                catch { }
            }

            account.Ports = new List<int>(Ports);
            if (peerEndpoint != null)
            {
                account.EndpointHost = peerEndpoint.GetString("host", "");
                List<object> endpointPorts = peerEndpoint.GetArray("ports");
                if (endpointPorts.Count > 0)
                {
                    account.Ports = new List<int>();
                    foreach (object item in endpointPorts)
                    {
                        int port;
                        if (int.TryParse(Convert.ToString(item, CultureInfo.InvariantCulture), out port) && port > 0)
                            account.Ports.Add(port);
                    }
                }
                string v4 = peerEndpoint.GetString("v4", "");
                if (!string.IsNullOrEmpty(v4)) account.EndpointV4 = StripPort(v4);
                string v6 = peerEndpoint.GetString("v6", "");
                if (!string.IsNullOrEmpty(v6)) account.EndpointV6 = StripV6Port(v6);
            }

            if (string.IsNullOrEmpty(account.AddressV4) || string.IsNullOrEmpty(account.PeerPublicKey)) return null;
            return account;
        }

        /// <summary>Reads the WARP identity out of an existing WarpCord/NetCord install, read-only.</summary>
        public static WarpAccount ImportFromOldApps()
        {
            string[] accounts = new string[]
            {
                @"C:\ProgramData\DiscordTunnel\account.json",
                @"C:\ProgramData\NetCord\account.json"
            };
            foreach (string path in accounts)
            {
                WarpAccount imported = ImportAccountFile(path);
                if (imported != null) return imported;
            }

            string[] candidates = new string[]
            {
                @"C:\ProgramData\NestOfNET\config.json",
                @"C:\ProgramData\DiscordTunnel\config.json",
                @"C:\ProgramData\NetCord\config.json"
            };
            foreach (string path in candidates)
            {
                if (!File.Exists(path)) continue;
                JsonObject config = Json.ReadFile(path);
                if (config == null) continue;
                List<object> endpoints = config.GetArray("endpoints");
                foreach (object item in endpoints)
                {
                    JsonObject endpoint = item as JsonObject;
                    if (endpoint == null || endpoint.GetString("type", "") != "wireguard") continue;
                    List<object> peers = endpoint.GetArray("peers");
                    if (peers.Count == 0) continue;
                    JsonObject peer = peers[0] as JsonObject;
                    if (peer == null) continue;

                    var account = new WarpAccount();
                    account.PrivateKey = endpoint.GetString("private_key", "");
                    account.PeerPublicKey = peer.GetString("public_key", "");
                    List<object> address = endpoint.GetArray("address");
                    if (address.Count > 0)
                    {
                        string value = Convert.ToString(address[0], CultureInfo.InvariantCulture);
                        account.AddressV4 = value.Split('/')[0];
                    }
                    account.Reserved = peer.GetInts("reserved");
                    if (account.Reserved.Count != 3) account.Reserved = new List<int>(new int[] { 0, 0, 0 });
                    account.EndpointV4 = peer.GetString("address", "");
                    account.Ports = new List<int>(new int[] { peer.GetInt("port", 2408) });
                    account.RegisteredAt = Util.Now();
                    account.Reused = true;
                    if (account.IsComplete)
                    {
                        Log.Info("Eski kurulumdan hesap okundu: " + path);
                        return account;
                    }
                }
            }
            return null;
        }

        private static WarpAccount ImportAccountFile(string path)
        {
            JsonObject json = Json.ReadFile(path);
            if (json == null) return null;
            var account = new WarpAccount();
            account.PrivateKey = json.GetString("PrivateKey", json.GetString("privateKey", ""));
            account.PublicKey = json.GetString("PublicKey", json.GetString("publicKey", ""));
            account.AddressV4 = json.GetString("AddressV4", json.GetString("addressV4", ""));
            account.AddressV6 = json.GetString("AddressV6", json.GetString("addressV6", ""));
            account.PeerPublicKey = json.GetString("PeerPublicKey", json.GetString("peerPublicKey", ""));
            account.ClientId = json.GetString("ClientId", json.GetString("clientId", ""));
            account.DeviceId = json.GetString("DeviceId", json.GetString("deviceId", ""));
            account.AccountId = json.GetString("AccountId", json.GetString("accountId", ""));
            account.EndpointV4 = StripPort(json.GetString("EndpointV4", json.GetString("endpointV4", "")));
            account.EndpointV6 = StripV6Port(json.GetString("EndpointV6", json.GetString("endpointV6", "")));
            account.EndpointHost = json.GetString("EndpointHost", json.GetString("endpointHost", ""));
            account.Reserved = json.GetInts("Reserved");
            if (account.Reserved.Count != 3) account.Reserved = json.GetInts("reserved");
            if (account.Reserved.Count != 3) account.Reserved = new List<int>(new int[] { 0, 0, 0 });
            account.Ports = json.GetInts("Ports");
            if (account.Ports.Count == 0) account.Ports = json.GetInts("ports");
            account.RegisteredAt = json.GetString("RegisteredAt", Util.Now());
            account.Reused = true;
            if (!account.IsComplete) return null;
            if (account.Ports.Count == 0) account.Ports = new List<int>(Ports);
            Log.Info("Eski kurulumdan WARP hesabı okundu: " + path);
            return account;
        }

        public static List<EndpointCandidate> Candidates(WarpAccount account, int max)
        {
            var list = new List<EndpointCandidate>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string, int, string> add = delegate(string address, int port, string label)
            {
                if (list.Count >= max || string.IsNullOrEmpty(address) || port <= 0) return;
                string key = address + "|" + port;
                if (seen.Contains(key)) return;
                seen.Add(key);
                list.Add(new EndpointCandidate { Address = address, Port = port, Label = label });
            };

            string primary = !string.IsNullOrEmpty(account.EndpointV4) ? account.EndpointV4 : "162.159.192.1";
            var ports = new List<int>();
            if (account.Ports != null)
            {
                foreach (int port in account.Ports) if (!ports.Contains(port)) ports.Add(port);
            }
            foreach (int port in Ports) if (!ports.Contains(port)) ports.Add(port);

            // Anycast addresses first: a registered endpoint can be blackholed on
            // some Turkish lines, and waiting on it would eat the connect budget.
            foreach (string ip in AnycastV4)
            {
                add(ip, 2408, "v4");
                add(ip, 500, "v4");
            }
            foreach (int port in ports) add(primary, port, "v4");
            if (Network.HasIpv6())
            {
                if (!string.IsNullOrEmpty(account.EndpointV6)) add(account.EndpointV6, 2408, "v6");
                add("2606:4700:d0::a29f:c001", 2408, "v6");
            }
            return list;
        }

        private static string StripPort(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            int colon = value.LastIndexOf(':');
            if (colon > 0 && value.IndexOf(']') < 0) return value.Substring(0, colon);
            return value;
        }

        private static string StripV6Port(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.StartsWith("["))
            {
                int close = value.IndexOf(']');
                if (close > 0) return value.Substring(1, close - 1);
            }
            int colon = value.LastIndexOf(':');
            if (colon > 0 && value.IndexOf("::", StringComparison.Ordinal) >= 0) return value.Substring(0, colon);
            return value;
        }
    }

    internal sealed class EndpointCandidate
    {
        public string Address = "";
        public int Port;
        public string Label = "";
        public override string ToString() { return Address + ":" + Port; }
    }

    internal sealed class EndpointProbe
    {
        public string Address = "";
        public int Port;
        public string Label = "";
        public bool Ok;
        public int Ms = -1;
        public string Detail = "";
        public string Kind = "";
    }
}
