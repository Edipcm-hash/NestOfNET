using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NestOfNET.Engine
{
    internal static class SelfTest
    {
        private static int _passed;
        private static int _failed;
        private static readonly List<string> Failures = new List<string>();

        public static int Run()
        {
            string temp = Path.Combine(Path.GetTempPath(), "nest-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(temp);
            Paths.UseDataDir(temp);
            try
            {
                Section("JSON");
                TestJson();
                Section("Kripto");
                TestCrypto();
                Section("Kapsam");
                TestScope();
                Section("Tarayıcı");
                TestBrowser();
                Section("Yapılandırma");
                TestConfig();
                Section("Parçalayıcı");
                TestFrag();
                Section("Yardımcılar");
                TestUtil();
                Section("Hesap ve uçlar");
                TestWarp();
                Section("Ayarlar");
                TestSettings();
            }
            catch (Exception ex)
            {
                Check("selftest çöktü: " + ex.Message, false, ex.ToString());
            }
            finally
            {
                Paths.ResetOverrides();
                try { Directory.Delete(temp, true); } catch { }
            }

            Console.WriteLine();
            Console.WriteLine("NestOfNET motor selftest: " + _passed + "/" + (_passed + _failed) + " geçti");
            if (_failed > 0)
            {
                foreach (string failure in Failures) Console.WriteLine("  [FAIL] " + failure);
                return 1;
            }
            return 0;
        }

        private static void Section(string name) { Console.WriteLine("--- " + name); }

        private static void Check(string name, bool ok, string detail)
        {
            if (ok) { _passed++; return; }
            _failed++;
            Failures.Add(name + (string.IsNullOrEmpty(detail) ? "" : " (" + detail + ")"));
        }

        private static void Check(string name, bool ok) { Check(name, ok, ""); }

        private static void TestJson()
        {
            var obj = new JsonObject();
            obj["b"] = 1;
            obj["a"] = "iki";
            string text = Json.Serialize(obj, false);
            Check("JSON sıra korunur", text.IndexOf("\"b\"") < text.IndexOf("\"a\""));
            Check("JSON dize kaçışı", Json.Serialize("a\"b\\c\n", false) == "\"a\\\"b\\\\c\\n\"");

            JsonObject parsed = Json.ParseObject("{\"x\":{\"y\":[1,2,true,null,\"z\"]},\"n\":42}");
            Check("JSON iç içe", parsed.GetObject("x").GetArray("y").Count == 5);
            Check("JSON sayı", parsed.GetInt("n", 0) == 42);
            Check("JSON bool", (bool)parsed.GetObject("x").GetArray("y")[2]);
            Check("JSON null", parsed.GetObject("x").GetArray("y")[3] == null);

            var round = new JsonObject();
            round["tr"] = "Türkçe · ğüşiöç";
            string json = Json.Serialize(round, true);
            JsonObject again = Json.ParseObject(json);
            Check("JSON UTF-8 tur", again.GetString("tr", "") == "Türkçe · ğüşiöç");

            string path = Path.Combine(Paths.DataDir, "json-test.json");
            Json.WriteFile(path, round);
            Check("JSON dosya", Json.ReadFile(path) != null && File.Exists(path));
            Check("JSON bozuk", Json.TryParseObject("{bozuk") == null);
        }

        private static void TestCrypto()
        {
            byte[] alice = Hex("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a");
            byte[] bob = Hex("5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb");
            byte[] alicePublic = X25519.PublicKey(alice);
            byte[] bobPublic = X25519.PublicKey(bob);
            Check("X25519 Alice public", HexString(alicePublic) == "8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a");
            Check("X25519 Bob public", HexString(bobPublic) == "de9edb7d7b7dc1b4d35b61c2ece435373f8343c85b78674dadfc7e146f882b4f");
            Check("X25519 paylaşılan sır", HexString(X25519.ScalarMult(alice, bobPublic)) ==
                "4a5d9d5ba4ce2de1728e3bf480350f25e07e21c947d19e3376f09b3c1e161742");
            Check("rastgele bayt", X25519.RandomBytes(32).Length == 32);
            Check("rastgele hex", X25519.RandomHex(8).Length == 16);
        }

        private static void TestScope()
        {
            ScopeConfig scope = ScopeConfig.Default();
            Check("varsayılan Discord", scope.Profiles.Exists(delegate(ScopeProfile p) { return p.Id == "discord" && p.Enabled; }));
            Check("varsayılan tarayıcı", scope.Profiles.Exists(delegate(ScopeProfile p) { return p.Id == "browser"; }));
            Check("tüm uygulamalar kapalı", !scope.AllApps);

            ScopeConfig hostile = ScopeConfig.Default();
            hostile.Profiles[0].ProcessNames.Add("kötü.exe;rm -rf");
            hostile.Profiles[0].DomainSuffixes.Add("kötü..com");
            hostile.Profiles[0].DomainSuffixes.Add("discord.com");
            hostile.Validate();
            Check("süreç adı temizliği", !hostile.Profiles[0].ProcessNames.Exists(delegate(string p) { return p.Contains(";"); }));
            Check("alan adı temizliği", !hostile.Profiles[0].DomainSuffixes.Exists(delegate(string d) { return d.Contains(".."); }));
            Check("Discord kuralları sabit", hostile.Profiles[0].DomainSuffixes.Contains("discord.com"));

            var browser = new BrowserInfo();
            browser.Ok = true;
            browser.Name = "Test Tarayıcı";
            browser.Family = "brave";
            browser.Exe = @"C:\Program Files\Test\app.exe";
            browser.ProcessNames = new List<string>(new string[] { "app.exe" });
            browser.PathRegex = @"(?i)^C:\\Program Files\\Test\\.*$";
            scope.ApplyBrowser(browser);
            ScopeProfile profile = scope.BrowserProfile();
            Check("tarayıcı profili", profile.Name == "Test Tarayıcı" && profile.ProcessNames.Contains("app.exe"));

            string exe = Path.Combine(Paths.DataDir, "dummy-app.exe");
            File.WriteAllText(exe, "x");
            ScopeProfile custom = scope.AddApp(exe, "Dummy");
            Check("özel uygulama", custom != null && custom.Id.StartsWith("app:") && custom.ProcessNames.Contains("dummy-app.exe"));
            Check("özel uygulama regex", custom.PathRegexes.Count == 1 && custom.PathRegexes[0].StartsWith("(?i)^"));
            Check("özel uygulama kaldır", scope.RemoveApp(custom.Id));
            Check("discord kaldırılamaz", !scope.RemoveApp("discord"));

            int before = scope.Profiles.Count;
            scope.Save();
            ScopeConfig loaded = ScopeConfig.Load();
            Check("kapsam kaydet/yükle", loaded.Profiles.Count == before);

            ScopeConfig all = ScopeConfig.Default();
            all.AllApps = true;
            JsonObject json = ConfigBuilder.Tunnel(all, "dpi", null, null, 1081, 9099, "x", Path.Combine(Paths.DataDir, "t.log"));
            JsonObject route = json.GetObject("route");
            Check("tüm uygulamalar final", route.GetString("final", "") == "frag");
        }

        private static void TestBrowser()
        {
            Check("exe ayıklama tırnaklı", BrowserDetector.ExtractExe("\"C:\\Program Files\\Brave\\brave.exe\" --single-argument") == @"C:\Program Files\Brave\brave.exe");
            Check("exe ayıklama tırnaksız", BrowserDetector.ExtractExe("C:\\Program Files\\Mozilla Firefox\\firefox.exe -osint") == @"C:\Program Files\Mozilla Firefox\firefox.exe");
            Check("exe ayıklama boş", BrowserDetector.ExtractExe("") == "");
        }

        private static void TestConfig()
        {
            ScopeConfig scope = ScopeConfig.Default();
            scope.ApplyBrowser(new BrowserInfo
            {
                Ok = true,
                Name = "Brave",
                Family = "brave",
                Exe = @"D:\Brave\BraveSoftware\Brave-Browser\Application\brave.exe",
                ProcessNames = new List<string>(new string[] { "brave.exe" }),
                PathRegex = @"(?i)^D:\\Brave\\BraveSoftware\\Brave-Browser\\Application\\.*$"
            });

            JsonObject dpi = ConfigBuilder.Tunnel(scope, "dpi", null, null, 1081, 9099, "secret", Path.Combine(Paths.DataDir, "tunnel.log"));
            List<object> inbounds = dpi.GetArray("inbounds");
            Check("TUN adı", inbounds.Count == 1 && ((JsonObject)inbounds[0]).GetString("interface_name", "") == AppInfo.TunName);
            Check("DPI frag outbound", ContainsOutbound(dpi, "frag", "http"));
            Check("DPI DoH detour", DnsDetour(dpi) == "frag");
            Check("DPI süreç kuralı", RuleHasProcess(dpi, "Discord.exe"));
            Check("DPI final direct", dpi.GetObject("route").GetString("final", "") == "direct");
            Check("DPI engine kapsam dışı", !RuleHasProcess(dpi, AppInfo.EngineFile));

            var account = new WarpAccount
            {
                PrivateKey = Convert.ToBase64String(X25519.RandomBytes(32)),
                PeerPublicKey = "bmXOC+F1FxEMF9dyiK2H5/1SUtzH0JuVo51h2wPfgyo=",
                AddressV4 = "172.16.0.2",
                Reserved = new List<int>(new int[] { 0, 0, 0 })
            };
            var endpoint = new EndpointCandidate { Address = "162.159.192.1", Port = 2408, Label = "v4" };
            JsonObject warp = ConfigBuilder.Tunnel(scope, "warp", account, endpoint, 0, 9099, "secret", Path.Combine(Paths.DataDir, "tunnel.log"));
            Check("WARP endpoint", warp.GetArray("endpoints").Count == 1 &&
                ((JsonObject)warp.GetArray("endpoints")[0]).GetString("type", "") == "wireguard");
            Check("WARP engine kapsam içi", RuleHasProcess(warp, AppInfo.EngineFile));
            Check("WARP frag yok", !ContainsOutbound(warp, "frag", "http"));

            JsonObject probe = ConfigBuilder.Probe(account, endpoint, 18080, Path.Combine(Paths.DataDir, "probe.log"));
            Check("sınama inbound", probe.GetArray("inbounds").Count == 1 &&
                ((JsonObject)probe.GetArray("inbounds")[0]).GetString("type", "") == "mixed");
            Check("sınama endpoint", probe.GetArray("endpoints").Count == 1);

            string serialized = Json.Serialize(warp, false);
            Check("config JSON", serialized.Contains("\"route\"") && serialized.Contains("\"wireguard\""));
            Check("config tekrar ayrıştır", Json.TryParseObject(serialized) != null);
        }

        private static bool ContainsOutbound(JsonObject config, string tag, string type)
        {
            foreach (object item in config.GetArray("outbounds"))
            {
                JsonObject outbound = item as JsonObject;
                if (outbound != null && outbound.GetString("tag", "") == tag && outbound.GetString("type", "") == type) return true;
            }
            return false;
        }

        private static string DnsDetour(JsonObject config)
        {
            JsonObject dns = config.GetObject("dns");
            if (dns == null) return "";
            List<object> servers = dns.GetArray("servers");
            if (servers.Count == 0) return "";
            JsonObject server = servers[0] as JsonObject;
            return server == null ? "" : server.GetString("detour", "");
        }

        private static bool RuleHasProcess(JsonObject config, string process)
        {
            JsonObject route = config.GetObject("route");
            if (route == null) return false;
            foreach (object item in route.GetArray("rules"))
            {
                JsonObject rule = item as JsonObject;
                if (rule == null) continue;
                foreach (string value in rule.GetStrings("process_name"))
                    if (string.Equals(value, process, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static void TestFrag()
        {
            string host;
            int port;
            Check("host:port", FragProxy.SplitHostPort("example.com:443", out host, out port) && host == "example.com" && port == 443);
            Check("IPv6 host", FragProxy.SplitHostPort("[2606:4700::1]:8443", out host, out port) && host == "2606:4700::1" && port == 8443);
            Check("varsayılan port", FragProxy.SplitHostPort("example.com", out host, out port) && port == 443);

            byte[] hello = SyntheticClientHello("discord.com");
            int[] sni = FragProxy.FindSni(hello);
            Check("SNI bulundu", sni != null && sni[1] == "discord.com".Length);
            if (sni != null)
            {
                string found = Encoding.ASCII.GetString(hello, sni[0], sni[1]);
                Check("SNI değeri", found == "discord.com");
            }
            List<byte[]> records = FragProxy.RewriteClientHello(hello, 2);
            Check("ClientHello iki kayıt", records != null && records.Count == 2);
            if (records != null && records.Count == 2)
            {
                int total = 0;
                foreach (byte[] record in records) { total += record.Length; Check("kayıt TLS başlığı", record[0] == 0x16 && record[1] == 0x03); }
                Check("kayıt boyutu korunur", total == hello.Length + (records.Count - 1) * 5);
                var body = new List<byte>();
                foreach (byte[] record in records)
                    for (int i = 5; i < record.Length; i++) body.Add(record[i]);
                bool same = body.Count == hello.Length - 5;
                for (int i = 0; same && i < body.Count; i++) if (body[i] != hello[i + 5]) same = false;
                Check("ClientHello yükü korunur", same);
            }
            Check("TLS olmayan yük", FragProxy.RewriteClientHello(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 }, 2) == null);
        }

        private static byte[] SyntheticClientHello(string hostname)
        {
            byte[] host = Encoding.ASCII.GetBytes(hostname);
            var body = new List<byte>();
            body.Add(0x01);
            body.Add(0); body.Add(0); body.Add(0); // handshake length placeholder
            body.Add(0x03); body.Add(0x03);
            for (int i = 0; i < 32; i++) body.Add((byte)i);
            body.Add(0); // session id length
            body.Add(0); body.Add(2); // cipher suites length
            body.Add(0x13); body.Add(0x01);
            body.Add(1); body.Add(0); // compression
            int extLength = 4 + 2 + 1 + 2 + host.Length;
            body.Add((byte)(extLength >> 8)); body.Add((byte)(extLength & 0xFF));
            body.Add(0); body.Add(0); // SNI type
            int sniLength = 2 + 1 + 2 + host.Length;
            body.Add((byte)(sniLength >> 8)); body.Add((byte)(sniLength & 0xFF));
            int listLength = 1 + 2 + host.Length;
            body.Add((byte)(listLength >> 8)); body.Add((byte)(listLength & 0xFF));
            body.Add(0); // host_name
            body.Add((byte)(host.Length >> 8)); body.Add((byte)(host.Length & 0xFF));
            body.AddRange(host);

            int handshakeLength = body.Count - 4;
            body[1] = (byte)((handshakeLength >> 16) & 0xFF);
            body[2] = (byte)((handshakeLength >> 8) & 0xFF);
            body[3] = (byte)(handshakeLength & 0xFF);

            var record = new List<byte>();
            record.Add(0x16); record.Add(0x03); record.Add(0x01);
            record.Add((byte)(body.Count >> 8)); record.Add((byte)(body.Count & 0xFF));
            record.AddRange(body);
            return record.ToArray();
        }

        private static void TestUtil()
        {
            Check("bayt biçimi", Util.FormatBytes(0) == "0 B" && Util.FormatBytes(1024) == "1.00 KB");
            Check("hız biçimi", Util.FormatRate(2048).EndsWith("/s"));
            Check("süre biçimi", Util.FormatDuration(65).Contains("1d"));
            Check("sürüm karşılaştırma", Util.CompareVersions("1.10.0", "1.9.9") > 0);
            Check("sürüm eşit", Util.CompareVersions("v1.0.0", "1.0") == 0);
            Check("regex kaçışı", Util.EscapeRegex(@"C:\a.b").Contains("\\."));
            Check("SHA1", Util.Sha1Hex("abc").StartsWith("a9993e36"));
            Check("IPv4 doğrulama", Util.IsValidIpv4("1.1.1.1") && !Util.IsValidIpv4("1.1.1"));
            Check("tekilleştirme", Util.Dedupe(new string[] { "a", "A", "b" }).Count == 2);
            Check("kısaltma", Util.Truncate("abcdef", 4).Length == 4);
        }

        private static void TestWarp()
        {
            var account = new WarpAccount
            {
                PrivateKey = "private",
                PeerPublicKey = "peer",
                AddressV4 = "172.16.0.2",
                Reserved = new List<int>(new int[] { 1, 2, 3 }),
                Ports = new List<int>(new int[] { 2408 })
            };
            Check("hesap tam", account.IsComplete);
            WarpAccount loaded = WarpAccount.FromJson(account.ToJson());
            Check("hesap JSON", loaded != null && loaded.AddressV4 == "172.16.0.2" && loaded.Reserved.Count == 3);
            List<EndpointCandidate> candidates = Warp.Candidates(account, 6);
            Check("uç adayları", candidates.Count > 0 && candidates.Count <= 6);
            var seen = new HashSet<string>();
            bool unique = true;
            foreach (EndpointCandidate candidate in candidates) if (!seen.Add(candidate.ToString())) unique = false;
            Check("uçlar tekil", unique);
            Check("uç portu", candidates[0].Port > 0);
        }

        private static void TestSettings()
        {
            EngineSettings settings = EngineSettings.Load();
            settings.Mode = "dpi";
            settings.AutoConnect = false;
            settings.PausedApps.Add(new PausedApp
            {
                App = "WarpCord",
                DataDir = @"C:\ProgramData\DiscordTunnel",
                Tasks = new List<string>(new string[] { "DiscordOnlyTunnel" }),
                Running = new List<string>(new string[] { "DiscordOnlyTunnel" })
            });
            settings.Save();
            EngineSettings again = EngineSettings.Load();
            Check("ayar modu", again.Mode == "dpi");
            Check("ayar autoConnect", !again.AutoConnect);
            Check("ayar duraklatma", again.PausedApps.Count == 1 && again.PausedApps[0].App == "WarpCord");
        }

        private static byte[] Hex(string value)
        {
            byte[] result = new byte[value.Length / 2];
            for (int i = 0; i < result.Length; i++)
                result[i] = byte.Parse(value.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return result;
        }

        private static string HexString(byte[] value)
        {
            var builder = new StringBuilder();
            foreach (byte b in value) builder.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return builder.ToString();
        }
    }
}
