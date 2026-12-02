using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace NestOfNET
{
    internal static class L10n
    {
        public static string Lang = "tr";

        private static readonly Dictionary<string, string> En = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Genel Bakış", "Overview" },
            { "Kapsam", "Scope" },
            { "Ağ", "Network" },
            { "Günlük", "Logs" },
            { "Ayarlar", "Settings" },
            { "Hakkında", "About" },
            { "ÇALIŞMA ALANI", "WORKSPACE" },
            { "SİSTEM", "SYSTEM" },
            { "Tek yuva, tüm bağlantılar.", "One nest, every connection." },
            { "Tünele giren uygulamalar. Diğer her şey normal hattında kalır.", "Apps that use the tunnel. Everything else stays on your normal route." },
            { "Motor modu, uç seçimi ve tünel sağlığı.", "Engine mode, endpoint choice and tunnel health." },
            { "Motor, tünel, parçalayıcı ve koruyucu olayları.", "Engine, tunnel, fragmenter and guardian events." },
            { "NestOfNET'i kendi kullanımına göre ayarla.", "Tune NestOfNET for the way you work." },
            { "TEHLİKELİ BÖLGE", "DANGER ZONE" },
            { "Bağlantıyı ve tüm izleri kaldır", "Remove the tunnel and every trace" },
            { "Servisi, TUN adaptörünü, rota ve güvenlik duvarı kurallarını, görevleri ve tüm NestOfNET verilerini siler. WarpCord/NetCord görevleri geri açılır; onların verileri korunur.", "Removes the service, TUN adapter, routes, firewall rules, tasks and all NestOfNET data. WarpCord/NetCord tasks are restored; their data is kept." },
            { "Bu işlem geri alınamaz. Uygulama klasörü (dist) silinmez.", "This cannot be undone. The application folder (dist) is not deleted." },
            { "Tamamen Kapat ve Sıfırla", "Shut Down and Reset" },
            { "NestOfNET, WarpCord ve NetCord'un birleşik halidir.", "NestOfNET is the merged successor of WarpCord and NetCord." },
            { "Kurulu değil", "Not installed" },
            { "KURULU DEĞİL", "NOT INSTALLED" },
            { "KAPALI", "OFF" },
            { "BAĞLI", "CONNECTED" },
            { "SORUN VAR", "PROBLEM" },
            { "BAĞLANIYOR", "CONNECTING" },
            { "Kur ve Bağlan", "Install & Connect" },
            { "Bağlan", "Connect" },
            { "Bağlantıyı Kes", "Disconnect" },
            { "Yeniden", "Reconnect" },
            { "Yeniden Bağla", "Reconnect" },
            { "Onar", "Repair" },
            { "İptal", "Cancel" },
            { "Çalışıyor…", "Working…" },
            { "GECİKME", "LATENCY" },
            { "İNDİRME", "DOWNLOAD" },
            { "YÜKLEME", "UPLOAD" },
            { "ÇIKIŞ IP", "EXIT IP" },
            { "ölçülmedi", "not measured" },
            { "CANLI TRAFİK", "LIVE TRAFFIC" },
            { "son 60 sn", "last 60s" },
            { "BAĞLANTI", "CONNECTION" },
            { "BAĞLANTI DURUMU", "CONNECTION STATE" },
            { "Mod", "Mode" },
            { "Uç", "Endpoint" },
            { "Parçalayıcı", "Fragmenter" },
            { "Süre", "Uptime" },
            { "Sağlayıcı", "Provider" },
            { "Bugün", "Today" },
            { "KAPSAM", "SCOPE" },
            { "Düzenle", "Edit" },
            { "SON OLAYLAR", "RECENT EVENTS" },
            { "VARSAYILAN TARAYICI", "DEFAULT BROWSER" },
            { "Discord", "Discord" },
            { "DISCORD", "DISCORD" },
            { "ÖZEL UYGULAMALAR", "CUSTOM APPS" },
            { "Uygulama ekle", "Add app" },
            { "+  Uygulama ekle", "+  Add app" },
            { "TÜMÜNÜ TÜNELLE", "TUNNEL EVERYTHING" },
            { "gelişmiş", "advanced" },
            { "KURAL ÖNİZLEMESİ", "RULE PREVIEW" },
            { "Yeniden tespit et", "Detect again" },
            { "Tespit ediliyor…", "Detecting…" },
            { "Tespit edildi", "Detected" },
            { "Bulunamadı", "Not found" },
            { "MOTOR", "ENGINE" },
            { "Otomatik", "Automatic" },
            { "WARP", "WARP" },
            { "DPI", "DPI" },
            { "WARP UÇLARI", "WARP ENDPOINTS" },
            { "Uçları test et", "Test endpoints" },
            { "TÜNEL AYRINTILARI", "TUNNEL DETAILS" },
            { "TANILAMA", "DIAGNOSTICS" },
            { "Tanı çalıştır", "Run diagnostics" },
            { "Kopyala", "Copy" },
            { "Temizle", "Clear" },
            { "Motor", "Engine" },
            { "Tünel", "Tunnel" },
            { "Koruyucu", "Guardian" },
            { "canlı", "live" },
            { "GENEL", "GENERAL" },
            { "GÖRÜNÜM", "APPEARANCE" },
            { "Dil", "Language" },
            { "Arayüz dili anında değişir.", "The interface language changes instantly." },
            { "Windows açılışında bağlan", "Connect at Windows startup" },
            { "Bilgisayar açılınca tünel kendiliğinden kurulur.", "The tunnel comes up automatically after boot." },
            { "Otomatik yedek motor", "Automatic fallback engine" },
            { "WARP trafik taşımazsa DPI'ya geçer.", "Falls back to DPI when WARP cannot carry traffic." },
            { "Tepsi simgesi", "Tray icon" },
            { "Kapatınca tepsiye küçülür.", "Minimizes to the tray when closed." },
            { "Bildirimler", "Notifications" },
            { "Tünel düşünce haber verir.", "Notifies you when the tunnel drops." },
            { "Başlat menüsüne kısayol ekle", "Add Start menu shortcut" },
            { "Veri klasörünü aç", "Open data folder" },
            { "Trafik sayaçlarını sıfırla", "Reset traffic counters" },
            { "Tanı paketi oluştur", "Create diagnostics bundle" },
            { "GÜNCELLEME", "UPDATE" },
            { "Güncellemeyi denetle", "Check for updates" },
            { "Kurulu sürüm: v1.0.0", "Installed version: v1.0.0" },
            { "Lisans", "License" },
            { "Arayüz", "Interface" },
            { "Komutlar", "Commands" },
            { "Komut paleti (Ctrl+K)", "Command palette (Ctrl+K)" },
            { "Ayarlar (Ctrl+,)", "Settings (Ctrl+,)" },
            { "Küçült", "Minimize" },
            { "Büyüt", "Maximize" },
            { "Kapat", "Close" },
            { "Hazır", "Ready" },
            { "Mod · —", "Mode · —" },
            { "Motor kapalı", "Engine off" },
            { "gömülü motor", "embedded engine" },
            { "klasör motoru", "folder engine" },
            { "otomatik", "automatic" },
            { "IP gizlenmiyor", "IP not hidden" },
            { "IP gizli", "IP hidden" },
            { "Tünel sağlıklı", "Tunnel healthy" },
            { "Tünelde sorun var", "Tunnel has a problem" },
            { "Tünel kapalı", "Tunnel off" },
            { "Bağlantı hazır", "Connection ready" },
            { "Yalnızca seçili uygulamalar", "Selected apps only" },
            { "Tüm uygulamalar", "All apps" },
            { "uygulama", "app" },
            { "süreç", "process" },
            { "alan adı", "domain" },
            { "Kuruluyor…", "Installing…" },
            { "Bağlanıyor…", "Connecting…" },
            { "Onarılıyor…", "Repairing…" },
            { "Kesiliyor…", "Disconnecting…" },
            { "İşlem sürüyor", "Working" },
            { "Tamam", "OK" },
            { "Hata", "Error" },
            { "Bağlandı", "Connected" },
            { "Bağlantı kesildi", "Disconnected" },
            { "Onarıldı", "Repaired" },
            { "Kapsam güncellendi", "Scope updated" },
            { "devralındı", "taken over" },
            { "özel uygulamalar", "custom apps" },
            { "Tünel kapalı. Bağlan düğmesine bas.", "Tunnel is off. Press Connect." },
            { "NestOfNET bu makinede henüz kurulmadı.", "NestOfNET is not installed on this machine yet." },
            { "WARP üzerinden", "via WARP" },
            { "DPI üzerinden", "via DPI" },
            { "Tarayıcı bulunamadı", "Browser not found" },
            { "Kurulum gerekiyor", "Install required" },
            { "Yönetici izni gerekiyor", "Administrator permission required" },
            { "İşlem iptal edildi", "Operation cancelled" },
            { "Günlük yolu", "Log path" },
            { "Motor kaynağı", "Engine source" },
            { "Bağlantı yok", "No connection" },
            { "Uç seçilmedi", "No endpoint selected" },
            { "Ölçülüyor…", "Measuring…" },
            { "Yeniden bağlanıyor…", "Reconnecting…" },
            { "Geçmiş", "History" },
            { "Bugünkü trafik", "Today's traffic" },
            { "Oturum", "Session" },
            { "Toplam", "Total" },
            { "Kur", "Install" },
            { "Kaldır", "Uninstall" },
            { "Aç", "Open" },
            { "Çıkış", "Exit" },
            { "Pencereye dön", "Show window" },
            { "Bildirim", "Notification" },
        };

        private static readonly Dictionary<string, string> Tr = new Dictionary<string, string>(StringComparer.Ordinal);

        static L10n()
        {
            foreach (var pair in En) Tr[pair.Value] = pair.Key;
        }

        public static void SetLanguage(string lang)
        {
            Lang = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "tr";
        }

        public static string T(string turkish)
        {
            if (string.IsNullOrEmpty(turkish)) return turkish;
            if (Lang == "en")
            {
                string value;
                return En.TryGetValue(turkish, out value) ? value : turkish;
            }
            return turkish;
        }

        /// <summary>Translates the literal strings already present in the XAML tree.</summary>
        public static void Apply(DependencyObject root)
        {
            if (root == null) return;
            var text = root as TextBlock;
            if (text != null)
            {
                string value = Translate(text.Text);
                if (value != null) text.Text = value;
            }
            var run = root as Run;
            if (run != null)
            {
                string value = Translate(run.Text);
                if (value != null) run.Text = value;
            }
            var control = root as ContentControl;
            if (control != null && control.Content is string)
            {
                string value = Translate((string)control.Content);
                if (value != null) control.Content = value;
            }
            var button = root as Button;
            if (button != null && button.ToolTip is string)
            {
                string value = Translate((string)button.ToolTip);
                if (value != null) button.ToolTip = value;
            }
            var border = root as Border;
            if (border != null && border.ToolTip is string)
            {
                string value = Translate((string)border.ToolTip);
                if (value != null) border.ToolTip = value;
            }

            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++) Apply(VisualTreeHelper.GetChild(root, i));
        }

        private static string Translate(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            if (Lang == "en")
            {
                string english;
                return En.TryGetValue(value, out english) ? english : null;
            }
            string turkish;
            return Tr.TryGetValue(value, out turkish) ? turkish : null;
        }

        public static int TranslationCount { get { return En.Count; } }
    }
}

