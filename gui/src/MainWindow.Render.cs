using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NestOfNET.Engine;

namespace NestOfNET
{
    internal sealed partial class MainWindow
    {
        private void ConfigureRender()
        {
            _renderMode = true;
            _demo = _options.Demo;
            _settings.TrayEnabled = true;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = 40;
            Top = 40;
            Width = _options.Width > 0 ? _options.Width : 1280;
            Height = _options.Height > 0 ? _options.Height : 820;
            _engine = new EngineClient();

            if (_demo)
            {
                _snap = BuildDemoSnapshot(_options.RenderState);
                _browser = _snap.Browser;
                _scope = BuildDemoScope();
                _events = DemoEvents(_snap);
            }
            else
            {
                _engine.Discover();
                _snap = _engine.Status();
                _browser = _snap.Browser;
                JsonObject scopeJson = _engine.Scope();
                _scope = scopeJson == null ? ScopeModel.LoadOrCreate(_snap, _browser) : ScopeModel.FromJson(scopeJson);
                _events = new List<EventItem>();
                PollEvents();
            }
            _lastEventSeq = _events.Count;
            _settings.AutoConnect = _snap.AutoConnect;
            _settings.AutoFallback = _snap.AutoFallback;
            string language = string.IsNullOrEmpty(_options.Language) ? "tr" : _options.Language;
            _settings.Language = language;

            L10n.SetLanguage(language);
            L10n.Apply(_root);
            _logSearch.Text = "ara…";
            ApplySnapshot(_snap);
            if (_demo)
            {
                ApplyTraffic(DemoTraffic());
            }
            else
            {
                JsonObject traffic = _engine.Traffic();
                if (traffic != null) ApplyTraffic(traffic);
            }
            _clockText.Text = DateTime.Now.ToString("HH:mm");
            RefreshScopeUi();
            RefreshEventList();
            if (_demo) FillDemoLogs(); else LoadLogs();
            SyncSettingsUi();
            ShowPage(string.IsNullOrEmpty(_options.RenderPage) ? "dashboard" : _options.RenderPage);
            if (_currentPage == "network") { if (_demo) FillDemoNetwork(); else RefreshNetworkUi(); }
            if (_currentPage == "logs") { if (_demo) FillDemoLogs(); else LoadLogs(); }
            if (_currentPage == "dashboard") RefreshHistory();

            Dispatcher.BeginInvoke(new Action(delegate
            {
                UpdateLayout();
                _orb.StopAnimation();
                Capture(_options.RenderPath);
            }), DispatcherPriority.ApplicationIdle);
        }

        private void Capture(string path)
        {
            try
            {
                double width = ActualWidth > 100 ? ActualWidth : Width;
                double height = ActualHeight > 100 ? ActualHeight : Height;
                _root.Measure(new Size(width, height));
                _root.Arrange(new Rect(0, 0, width, height));
                _root.UpdateLayout();

                int pixelWidth = (int)Math.Round(width);
                int pixelHeight = (int)Math.Round(height);
                var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(_root);

                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                    encoder.Save(stream);
                Console.WriteLine("render: " + path + " (" + pixelWidth + "x" + pixelHeight + ")");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("render hatası: " + ex);
            }
            finally
            {
                _exiting = true;
                Close();
                Application.Current.Shutdown(0);
            }
        }

        private Snapshot BuildDemoSnapshot(string state)
        {
            var json = new JsonObject();
            json["app"] = "NestOfNET";
            json["version"] = GuiPaths.Version;
            json["installed"] = state != "empty";
            json["running"] = state == "healthy" || state == "broken";
            json["healthy"] = state == "healthy";
            json["state"] = state == "empty" ? "not_installed" : (state == "broken" ? "degraded" : (state == "stopped" ? "disconnected" : "connected"));
            json["mode"] = "warp";
            json["modeLabel"] = "WARP";
            json["autoMode"] = true;
            json["fragPort"] = 1081;
            json["publicIp"] = state == "healthy" ? "104.28.249.207" : "203.0.113.10";
            json["lastError"] = state == "broken" ? "WARP tüneli trafik taşımıyor: TLS el sıkışması yeniden denenecek." : "";
            json["updatedAt"] = "2026-11-30 05:20:16";

            var endpoint = new JsonObject();
            endpoint["address"] = "162.159.192.2";
            endpoint["port"] = 2408;
            endpoint["ms"] = 84;
            json["endpoint"] = state == "healthy" ? endpoint : null;

            var tun = new JsonObject();
            tun["name"] = "NestOfNET";
            tun["present"] = state == "healthy" || state == "broken";
            tun["status"] = state == "healthy" || state == "broken" ? "Up" : "Down";
            tun["rxBytes"] = 38294711;
            tun["txBytes"] = 9912004;
            json["tun"] = tun;

            var dns = new JsonObject();
            dns["ok"] = state == "healthy";
            dns["ms"] = state == "healthy" ? 38 : -1;
            dns["detail"] = "1.1.1.1 · DoH";
            json["dns"] = dns;

            var internet = new JsonObject();
            internet["ok"] = state == "healthy";
            internet["ms"] = state == "healthy" ? 84 : -1;
            json["internet"] = internet;

            var latency = new JsonObject();
            latency["ok"] = state == "healthy";
            latency["ms"] = state == "healthy" ? 84 : -1;
            latency["samples"] = new object[] { 96, 88, 91, 84, 80, 83, 90, 79, 82, 86, 81, 84 };
            json["latency"] = latency;

            var provider = new JsonObject();
            provider["ip"] = state == "healthy" ? "104.28.249.207" : "203.0.113.10";
            provider["country"] = state == "healthy" ? "US" : "TR";
            provider["city"] = state == "healthy" ? "Izmir" : "Istanbul";
            provider["asn"] = state == "healthy" ? "13335" : "64500";
            provider["name"] = state == "healthy" ? "Cloudflare, Inc." : "Ornek ISS";
            provider["org"] = provider.GetString("name", "");
            json["provider"] = provider;

            var traffic = new JsonObject();
            traffic["rx"] = 38294711;
            traffic["tx"] = 9912004;
            traffic["rxBps"] = 1843200;
            traffic["txBps"] = 286720;
            traffic["todayRx"] = 128398411;
            traffic["todayTx"] = 38294110;
            json["traffic"] = traffic;

            var scope = new JsonObject();
            scope["allApps"] = false;

            var discord = new JsonObject();
            discord["id"] = "discord";
            discord["name"] = "Discord";
            discord["kind"] = "builtin";
            discord["enabled"] = true;
            discord["summary"] = "5 süreç · 10 alan adı";
            discord["processCount"] = 5;
            discord["domainCount"] = 10;

            var browser = new JsonObject();
            browser["id"] = "browser";
            browser["name"] = "Brave";
            browser["kind"] = "browser";
            browser["enabled"] = true;
            browser["summary"] = "1 süreç";
            browser["exe"] = @"D:\Brave\BraveSoftware\Brave-Browser\Application\brave.exe";
            browser["family"] = "brave";
            browser["processCount"] = 1;
            browser["domainCount"] = 0;

            var custom = new JsonObject();
            custom["id"] = "app:steam";
            custom["name"] = "Steam";
            custom["kind"] = "custom";
            custom["enabled"] = false;
            custom["summary"] = "1 süreç";
            custom["exe"] = @"D:\Steam\steam.exe";
            custom["processCount"] = 1;

            scope["profiles"] = new object[] { discord, browser, custom };
            var browserInfo = new JsonObject();
            browserInfo["ok"] = true;
            browserInfo["name"] = "Brave";
            browserInfo["family"] = "brave";
            browserInfo["exe"] = @"D:\Brave\BraveSoftware\Brave-Browser\Application\brave.exe";
            scope["browser"] = browserInfo;
            json["scope"] = scope;

            var host = new JsonObject();
            host["running"] = state != "empty";
            host["pid"] = 4216;
            host["uptimeSec"] = 512;
            host["controlPort"] = 9098;
            json["host"] = host;

            var paused = new List<object>();
            if (state == "healthy") paused.Add("WarpCord");
            json["pausedApps"] = paused;

            var heal = new JsonObject();
            heal["lastRun"] = "2026-11-30 05:12:00";
            heal["status"] = "healthy";
            heal["repairs"] = 2;
            json["heal"] = heal;

            var engine = new JsonObject();
            engine["autoConnect"] = true;
            engine["autoFallback"] = true;
            json["engine"] = engine;
            return Snapshot.From(json);
        }

        private ScopeModel BuildDemoScope()
        {
            JsonObject raw = Json.ReadFile(Path.Combine(GuiPaths.AppDir, "docs", "scope.demo.json"));
            if (raw != null) return ScopeModel.FromJson(raw);

            var json = new JsonObject();
            json["version"] = 1;
            json["mode"] = "auto";
            json["allApps"] = false;
            var profiles = new List<object>();

            var discord = new JsonObject();
            discord["id"] = "discord";
            discord["kind"] = "builtin";
            discord["name"] = "Discord";
            discord["enabled"] = true;
            discord["processNames"] = new object[] { "Discord.exe", "DiscordPTB.exe", "DiscordCanary.exe", "DiscordDevelopment.exe", "Update.exe" };
            discord["pathRegexes"] = new object[] { @"(?i).*[\\/]Discord[\\/].*" };
            discord["domainSuffixes"] = new object[]
            {
                "discord.com", "discord.gg", "discordapp.com", "discordapp.net", "discord.media",
                "discordstatus.com", "discord.co", "discordapp.io", "discordsays.com", "discordmerch.com"
            };
            profiles.Add(discord);

            var browser = new JsonObject();
            browser["id"] = "browser";
            browser["kind"] = "browser";
            browser["name"] = "Brave";
            browser["enabled"] = true;
            browser["exe"] = @"D:\Brave\BraveSoftware\Brave-Browser\Application\brave.exe";
            browser["family"] = "brave";
            browser["processNames"] = new object[] { "brave.exe" };
            browser["pathRegexes"] = new object[] { @"(?i)^D:\\Brave\\BraveSoftware\\Brave-Browser\\Application\\.*$" };
            browser["domainSuffixes"] = new object[0];
            profiles.Add(browser);

            var steam = new JsonObject();
            steam["id"] = "app:steam";
            steam["kind"] = "custom";
            steam["name"] = "Steam";
            steam["enabled"] = false;
            steam["exe"] = @"D:\Steam\steam.exe";
            steam["processNames"] = new object[] { "steam.exe" };
            steam["pathRegexes"] = new object[] { @"(?i)^D:\\Steam\\.*$" };
            steam["domainSuffixes"] = new object[0];
            profiles.Add(steam);

            json["profiles"] = profiles;
            var advanced = new JsonObject();
            advanced["mtu"] = 1400;
            advanced["tunAddress"] = "172.19.0.1/30";
            advanced["keepalive"] = 25;
            json["advanced"] = advanced;
            return ScopeModel.FromJson(json);
        }

        private List<EventItem> DemoEvents(Snapshot snapshot)
        {
            var events = new List<EventItem>();
            if (snapshot != null && snapshot.Installed)
            {
                events.Add(new EventItem { Seq = 1, Time = "05:09:54", Kind = "host", Text = "Motor başladı · 127.0.0.1:9098" });
                events.Add(new EventItem { Seq = 2, Time = "05:09:58", Kind = "connect", Text = "Bağlandı · WARP · 84 ms" });
                events.Add(new EventItem { Seq = 3, Time = "05:10:22", Kind = "mode", Text = "WARP sağlıksız: DPI motoruna geçildi" });
                events.Add(new EventItem { Seq = 4, Time = "05:12:00", Kind = "heal", Text = "Tünel süreçleri düştü, yeniden başlatıldı" });
            }
            return events;
        }

        private void FillDemoNetwork()
        {
            if (_endpointList == null) return;
            _endpointList.Children.Clear();
            _endpointList.Children.Add(MakeEndpointRow("162.159.192.2", 2408, true, "84 ms"));
            _endpointList.Children.Add(MakeEndpointRow("162.159.192.1", 500, true, "96 ms"));
            _endpointList.Children.Add(MakeEndpointRow("188.114.96.1", 2408, true, "121 ms"));
            _endpointList.Children.Add(MakeEndpointRow("162.159.193.1", 4500, false, "zaman aşımı"));
            _diagnosticsList.Children.Clear();
            AddDiagnosticRow(true, "TUN adaptörü", "NestOfNET · Up", "");
            AddDiagnosticRow(true, "DNS", "tünel içi DoH · 38 ms", "38 ms");
            AddDiagnosticRow(true, "Discord API", "57 ms", "57 ms");
            AddDiagnosticRow(true, "Çıkış IP", "104.28.249.207", "");
            AddDiagnosticRow(true, "UDP (STUN)", "STUN yanıtı alındı", "121 ms");
            AddDiagnosticRow(true, "WARP hesabı", "172.16.0.2", "");
            AddDiagnosticRow(true, "Tarayıcı", "Brave · brave.exe", "");
        }

        private JsonObject DemoTraffic()
        {            var samples = new List<object>();
            double[] wave = new double[]
            {
                0.18, 0.26, 0.22, 0.34, 0.42, 0.38, 0.51, 0.63, 0.58, 0.49,
                0.44, 0.52, 0.67, 0.81, 0.74, 0.66, 0.72, 0.88, 0.95, 0.82,
                0.71, 0.64, 0.58, 0.67, 0.76, 0.71, 0.63, 0.55, 0.61, 0.73,
                0.86, 0.92, 0.84, 0.76, 0.68, 0.61, 0.57, 0.66, 0.74, 0.69,
                0.58, 0.49, 0.43, 0.52, 0.61, 0.57, 0.48, 0.41, 0.36, 0.44,
                0.53, 0.61, 0.56, 0.47, 0.39, 0.34, 0.42, 0.51, 0.46, 0.38
            };
            for (int i = 0; i < wave.Length; i++)
            {
                var sample = new JsonObject();
                sample["t"] = 1000 + i;
                sample["down"] = (long)(wave[i] * 2400000);
                sample["up"] = (long)(wave[i] * 2400000 * 0.18 + 60000);
                samples.Add(sample);
            }
            var json = new JsonObject();
            json["samples"] = samples;
            json["todayRx"] = 128398411;
            json["todayTx"] = 38294110;
            return json;
        }

        private void FillDemoLogs()
        {
            var document = new FlowDocument();
            document.PagePadding = new Thickness(0);
            document.FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New");
            document.FontSize = 11;
            string[] lines = new string[]
            {
                "=== NestOfNET host 2026-11-30 05:19:52 ===",
                "05:19:52  [ -- ] Motor ikilileri denetleniyor",
                "05:19:52  [ OK ] Varsayılan tarayıcı: Brave (D:\\Brave\\...\\brave.exe)",
                "05:19:53  [ -- ] Tünel yapılandırması üretiliyor",
                "05:19:53  [ -- ] sing-box yapılandırmayı denetliyor",
                "05:19:53  [ OK ] WarpCord görevleri NestOfNET için duraklatıldı (silinmedi)",
                "05:19:53  ====> WARP uçları deneniyor (6 aday)",
                "05:19:54  [ OK ] 162.159.192.2:2408 -> 84 ms",
                "05:19:54  [ OK ] sing-box başladı (pid 13016)",
                "05:19:55  [ OK ] Tünel hazır · WARP · 84 ms",
                "05:20:04  [ -- ] Sağlayıcı: 13335 · Cloudflare, Inc.",
                "05:20:14  [ OK ] DNS · DoH üzerinden 38 ms",
                "05:20:24  [WARN] Bant genişliği düşük: 1.8 MB/s",
                "05:20:34  [ OK ] Tünel sağlıklı · 84 ms · 38 ms DNS",
                "05:20:44  [ -- ] Trafik sayacı: ↓ 38.3 MB · ↑ 9.9 MB",
                "05:20:54  [ OK ] Kapsam: Discord + Brave + 0 özel uygulama",
                "05:21:04  [ -- ] Uç: 162.159.192.2:2408 (WARP)",
                "05:21:14  [ OK ] ICE/STUN yanıtı alındı (121 ms)",
                "05:21:24  [ -- ] Koruyucu: son onarım 05:12:00 · 2 onarım",
                "05:21:34  [ OK ] Motor sağlıklı · kontrol 127.0.0.1:9098"
            };
            foreach (string line in lines)
            {
                var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 1) };
                var run = new Run(line);
                run.Foreground = LineBrush(line);
                paragraph.Inlines.Add(run);
                document.Blocks.Add(paragraph);
            }
            _logText.Document = document;
            _logPathText.Text = GuiPaths.LogPath("engine");
            _logStatusText.Text = "demo";
        }

        public bool SmokeCheck(out string error)
        {
            error = "";
            try
            {
                if (_root == null) { error = "kök yok"; return false; }
                if (_orb == null || _graph == null) { error = "özel denetimler yok"; return false; }
                if (_primaryAction == null || _heroState == null) { error = "hero öğeleri yok"; return false; }
                if (_pageDashboard == null || _pageScope == null || _pageNetwork == null || _pageLogs == null) { error = "sayfalar yok"; return false; }
                if (L10n.TranslationCount < 50) { error = "çeviri tablosu eksik"; return false; }
                string engine = GuiPaths.ResolveEngine();
                if (string.IsNullOrEmpty(engine) || !File.Exists(engine)) { error = "motor bulunamadı"; return false; }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}

