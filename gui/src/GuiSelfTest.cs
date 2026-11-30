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
