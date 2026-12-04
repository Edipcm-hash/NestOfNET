using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using NestOfNET.Engine;

namespace NestOfNET
{
    internal static class GuiSelfTest
    {
        private static int _passed;
        private static int _failed;
        private static readonly List<string> Failures = new List<string>();

        public static int Run()
        {
            Section("Çeviri");
            Check("çeviri tablosu", L10n.TranslationCount >= 100);
            L10n.SetLanguage("en");
            Check("İngilizce bağlan", L10n.T("Bağlan") == "Connect");
            Check("Türkçe geri", L10n.T("Genel Bakış") == "Overview");
            L10n.SetLanguage("tr");
            Check("Türkçe kimlik", L10n.T("Bağlan") == "Bağlan");

            Section("Biçim");
            Check("bayt", Fmt.Bytes(1024) == "1.00 KB");
            Check("hız", Fmt.Rate(2048).EndsWith("/s"));
            Check("süre", Fmt.Duration(65).Contains("d"));
            Check("kısaltma", Fmt.Clip("abcdef", 4).Length == 4);
            Check("MS boş", Fmt.Ms(-1) == "—");

            Section("JSON");
            var json = new JsonObject();
            json["a"] = 1;
            json["b"] = "iki";
            JsonObject parsed = Json.ParseObject(Json.Serialize(json, false));
            Check("JSON tur", parsed.GetInt("a", 0) == 1 && parsed.GetString("b", "") == "iki");
            Check("JSON bozuk", Json.TryParseObject("{") == null);

            Section("Kapsam");
            ScopeModel scope = ScopeModel.Default(null, null);
            Check("varsayılan kapsam", scope.Profiles().Count == 2);
            Check("Discord açık", scope.Profiles().Exists(delegate(ScopeProfileView p) { return p.Id == "discord" && p.Enabled; }));
            var browser = new BrowserInfoView
            {
                Ok = true,
                Name = "Brave",
                Family = "brave",
                Exe = @"D:\Brave\BraveBrowser\brave.exe",
                PathRegex = @"(?i)^D:\\Brave\\.*$",
                ProcessNames = new List<string>(new string[] { "brave.exe" })
            };
            scope.ApplyBrowser(browser);
            Check("tarayıcı profili", scope.Find("browser").GetString("name", "") == "Brave");
            string dummy = Path.Combine(Path.GetTempPath(), "nest-gui-dummy.exe");
            File.WriteAllText(dummy, "x");
            ScopeProfileView added = scope.AddApp(dummy, "Dummy");
            Check("uygulama ekle", added != null && added.Id.StartsWith("app:"));
            Check("uygulama sayısı", scope.Profiles().Count == 3);
            scope.RemoveApp(added.Id);
            Check("uygulama çıkar", scope.Profiles().Count == 2);
            Check("mod", scope.Mode == "auto");

            Section("Durum");
            var snapshotJson = new JsonObject();
            snapshotJson["installed"] = true;
            snapshotJson["running"] = true;
            snapshotJson["healthy"] = true;
            snapshotJson["state"] = "connected";
            snapshotJson["mode"] = "warp";
            snapshotJson["modeLabel"] = "WARP";
            snapshotJson["publicIp"] = "104.28.249.207";
            var latency = new JsonObject();
            latency["ms"] = 84;
            snapshotJson["latency"] = latency;
            var traffic = new JsonObject();
            traffic["rx"] = 1024;
            traffic["tx"] = 2048;
            snapshotJson["traffic"] = traffic;
            var scopeJson = new JsonObject();
            scopeJson["profiles"] = new object[0];
            snapshotJson["scope"] = scopeJson;
            var snap = Snapshot.From(snapshotJson);
            Check("durum bağlı", snap.Connected && snap.Healthy);
            Check("gecikme", snap.Latency.Ms == 84);
            Check("trafik", snap.Traffic.Rx == 1024);
            Check("IP", snap.PublicIp == "104.28.249.207");

            Section("Renk");
            Check("bağlı renk", StatusOrb.StateColor("connected") == Color.FromRgb(77, 225, 193));
            Check("sorun rengi", StatusOrb.StateColor("degraded") == Color.FromRgb(255, 184, 107));
            Check("kapalı renk", StatusOrb.StateColor("disconnected") == Color.FromRgb(110, 128, 155));

            Section("Yollar");
            Check("veri klasörü", !string.IsNullOrEmpty(GuiPaths.DataDir));
            Check("sürüm", GuiPaths.Version == "2.0.0");
            Check("kontrol jetonu yolu", GuiPaths.TokenPath.EndsWith("control.token"));
            string engine = GuiPaths.ResolveEngine();
            Check("motor çözümleme", !string.IsNullOrEmpty(engine));

            Section("Günlük kuyruğu");
            string logPath = Path.Combine(Path.GetTempPath(), "nest-log-" + Guid.NewGuid().ToString("N") + ".log");
            string crlfPath = logPath + ".crlf";
            try
            {
                File.WriteAllText(logPath, "bir\niki\n");
                var reader = new LogTailReader();
                string[] first = reader.Read(logPath, 10);
                Check("günlük ilk okuma", first.Length == 2 && first[0] == "bir" && first[1] == "iki");
                File.AppendAllText(logPath, "üç\n");
                string[] second = reader.Read(logPath, 10);
                Check("günlük artımlı okuma", second.Length == 3 && second[2] == "üç");
                File.AppendAllText(logPath, "yarım");
                string[] third = reader.Read(logPath, 10);
                Check("günlük yarım satır bekletilir", third.Length == 3);
                File.AppendAllText(logPath, " satır\n");
                string[] fourth = reader.Read(logPath, 10);
                Check("günlük tamamlanan satır", fourth.Length == 4 && fourth[3] == "yarım satır");
                string[] limited = reader.Read(logPath, 2);
                Check("günlük son N satır", limited.Length == 2 && limited[1] == "yarım satır");
                File.WriteAllText(logPath, "yeni\n");
                string[] rotated = reader.Read(logPath, 10);
                Check("günlük küçülen dosya sıfırlanır", rotated.Length == 1 && rotated[0] == "yeni");
                File.WriteAllText(crlfPath, "a\r\nb\r\n");
                string[] crlf = new LogTailReader().Read(crlfPath, 10);
                Check("günlük CRLF temizlenir", crlf.Length == 2 && crlf[0] == "a" && crlf[1] == "b");

                var rendered = new List<string>(new string[] { "a", "b" });
                int cut, start;
                LogDelta.Compute(rendered, new List<string>(new string[] { "a", "b", "c" }), true, out cut, out start);
                Check("günlük ekleme deltası", cut == 0 && start == 2);
                LogDelta.Compute(rendered, new List<string>(new string[] { "a", "b", "b" }), true, out cut, out start);
                Check("günlük yinelenen satır", cut == 0 && start == 2);
                LogDelta.Compute(new List<string>(new string[] { "a", "b", "c" }),
                    new List<string>(new string[] { "b", "c", "d" }), true, out cut, out start);
                Check("günlük kayan pencere", cut == 1 && start == 2);
                LogDelta.Compute(rendered, new List<string>(new string[] { "x", "y" }), true, out cut, out start);
                Check("günlük uyuşmazlıkta yeniden kur", cut < 0);
                LogDelta.Compute(rendered, new List<string>(new string[] { "a", "b" }), false, out cut, out start);
                Check("günlük arama değişince yeniden kur", cut < 0);
            }
            catch { Check("günlük kuyruğu", false); }
            finally
            {
                try { File.Delete(logPath); } catch { }
                try { File.Delete(crlfPath); } catch { }
            }

            try { File.Delete(dummy); } catch { }

            Console.WriteLine();
            Console.WriteLine("NestOfNET arayüz selftest: " + _passed + "/" + (_passed + _failed) + " geçti");
            if (_failed > 0)
            {
                foreach (string failure in Failures) Console.WriteLine("  [FAIL] " + failure);
                return 1;
            }
            return 0;
        }

        private static void Section(string name) { Console.WriteLine("--- " + name); }

        private static void Check(string name, bool ok)
        {
            if (ok) { _passed++; return; }
            _failed++;
            Failures.Add(name);
        }
    }
}
