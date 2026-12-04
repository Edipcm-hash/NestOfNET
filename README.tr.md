# NestOfNET 2.0

**Tek yuva, tüm bağlantılar.** WarpCord (Discord tüneli) ve NetCord (tarayıcı tüneli)
emekliye ayrıldı; emekleri için teşekkürler. Artık tek uygulama **NestOfNET**: Discord,
varsayılan tarayıcı ve eklediğin uygulamalar aynı tünelden geçer; geri kalan her şey
normal hattında kalır.

Windows 10/11 (64-bit), yönetici hakkı ve internet yeterli. **PowerShell motoru, Python
ve .NET SDK gerekmez.** Veri düzlemi MIT lisanslı **Cable Engine**'dir; uygulama
`cable.exe` ve `wintun.dll` dosyalarını kendi içinde taşır.

![Genel Bakış](docs/ui-dashboard.png)

## v2.0'da yeni

- **Windows servisi** — `NestOfNET` servisi SCM tarafından yönetilir; çökünce 5/15/30
  saniyelik kademeli yeniden başlatma, açılışta otomatik başlatma. Görev Zamanlayıcı
  yalnızca yedek yoldur.
- **Kill switch** — tünel düşünce kapsamdaki uygulamaların yolu Windows Firewall ile
  bloklanır; tünel sağlıklı olunca kurallar kaldırılır. Servis yeniden başlarken de
  erken koruma uygulanır.
- **Profiller** — adlandırılmış kapsam profilleri; Wi-Fi SSID'si ve saat aralığına göre
  otomatik geçiş. Profil değişimi tüneli yeniden başlatır.
- **Kalıcı trafik geçmişi** — günlük toplamlar ve uygulama bazlı toplamlar
  `stats.json`'da tutulur; `/v1/stats` ile okunur.
- **Uç hafızası** — ağ başına çalışan uçlar, EWMA gecikmesi ve başarı sayısı
  `endpoints.json`'a yazılır; her bağlantıda yine canlı sınama yapılır.
- **Tek dosya, sıfır indirme** — motor, `cable.exe` ve imzalı `wintun.dll` gömülüdür;
  ilk kurulumda internetten ikili indirilmez.
- **Arayüz** — Profiller sayfası, kill switch anahtarı, servis durumu, 7 günlük trafik
  özeti ve güncellenmiş Türkçe/İngilizce metinler.

## Hızlı başlangıç

**Hazır ikili:** [NestOfNET.exe](https://github.com/Edipcm-hash/NestOfNET/releases/latest/download/NestOfNET.exe)
· [tek dosyalık zip](https://github.com/Edipcm-hash/NestOfNET/releases/latest/download/NestOfNET-2.0.0-win64.zip)

1. `dist\NestOfNET.exe` dosyasını aç (veya `NestOfNET.bat`).
2. **Kur ve Bağlan**'a bas, UAC'ı onayla. Servis kurulur, Cable Engine hazırlanır,
   WARP hesabı yoksa ücretsiz cihaz kaydı yapılır, uçlar sınanır ve çalışan mod seçilir.
3. Discord'u ve tarayıcı sekmelerini yenile (**Ctrl+F5**).
4. Durdurmak için **Bağlantıyı Kes**. Servis ve veriler yerinde kalır.

Yönetici olarak alternatif kurulum:

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1
```

| Ne | Dosya |
|---|---|
| Arayüz + tek tık | `dist\NestOfNET.exe` |
| Motor (konsol) | `dist\NestOfNET.Engine.exe` |
| Cable Engine | `dist\cable.exe` |
| TUN sürücüsü | `dist\wintun.dll` |
| Kur / Kaldır | `install.ps1` / `uninstall.ps1` |
| Durum / Onar / Kaldır | `durum.bat` / `onar.bat` / `kaldir.bat` |

## Arayüz

| Kapsam | Profiller |
|---|---|
| ![Kapsam](docs/ui-scope.png) | ![Profiller](docs/ui-profiles.png) |

| Ağ | Ayarlar |
|---|---|
| ![Ağ](docs/ui-network.png) | ![Ayarlar](docs/ui-settings.png) |

- **Genel Bakış** — durum orbu, tek düğme, gecikme/indirme/yükleme/çıkış IP, 60 saniyelik
  trafik grafiği, 7 günlük özet, kapsam ve canlı olaylar.
- **Kapsam** — Discord, varsayılan tarayıcı ve özel uygulamalar; tek tek aç/kapat.
- **Profiller** — mevcut kapsamı profil olarak kaydet, profil seç, SSID + saat aralığı
  ile otomatik geçiş.
- **Ağ** — Otomatik/WARP/DPI, uç testi ve uç hafızası, TUN/DNS/parçalayıcı bilgileri.
- **Günlük** — Motor / Tünel / Parçalayıcı / Koruyucu sekmeleri, arama, kopyala.
- **Ayarlar** — dil, açılışta bağlan, otomatik yedek motor, kill switch, tepsi,
  bildirimler, servis durumu, kısayol, tanı paketi, güncelleme denetimi.
- **Tamamen Kapat ve Sıfırla** — Ayarlar → Tehlikeli Bölge'deki kırmızı buton; servisi,
  TUN'u, rotaları, firewall/kill switch kurallarını, görevleri ve tüm NestOfNET verilerini
  siler. Tek uygulama NestOfNET kalır; uygulama klasörü (`dist`) silinmez.

`Ctrl+K` komut paleti, `Ctrl+,` ayarlar, `F5` yenileme.

## Modlar

| Mod | Ne zaman | IP gizlenir | Kapsam |
|---|---|---|---|
| `warp` | Cloudflare WARP TLS taşıyorsa | Evet | Seçili süreçlerin TCP + UDP trafiği |
| `dpi` | WARP engelliyse (Superonline vb.) | Hayır | Seçili süreçlerin TCP trafiği; TLS ClientHello parçalanır |
| `auto` | Varsayılan | Duruma göre | Uçları sınar, taşımıyorsa DPI'a düşer |

DPI modu TLS el sıkışmasını iki TLS kaydına böler (RFC 8446 izin verir); DPI filtreleri
tam SNI'yı göremez. DNS, tünel içinden DoH ile çözülür. DPI modu IP'yi gizlemez; gizlilik
gerekiyorsa WARP modu kullanılmalıdır.

## Servis ve veri

| Yol | İçerik |
|---|---|
| `C:\ProgramData\NestOfNET` | Tüm veri, motor, Cable Engine, wintun |
| `NestOfNET` | Windows servisi (LocalSystem, otomatik) |
| `C:\ProgramData\NestOfNET\config.json` | Motor ayarları |
| `scope.json` / `profiles.json` | Kapsam ve profiller |
| `leak-guard.json` / `endpoints.json` | Kill switch kuralları / uç hafızası |
| `stats.json` / `events.jsonl` | Trafik geçmişi / olaylar |
| `host.log`, `tunnel.log` | Günlükler |
| `127.0.0.1:9098` | Yerel kontrol API'si (jetonlu) |

```powershell
sc.exe query NestOfNET
Start-Service NestOfNET
Stop-Service NestOfNET
dist\NestOfNET.Engine.exe --service-status --json
dist\NestOfNET.Engine.exe --leak-status --json
```

## Profiller

- **Varsayılan** — mevcut kapsam.
- **Kaydet** — mevcut kapsamı yeni profil yapar.
- **Otomatik** — aktif profilin SSID listesine geçerli ağı ekler; isteğe bağlı
  `HH:mm` başlangıç/bitiş aralığıyla sınırlar.
- Profil değişince tünel yeni kapsamla yeniden başlar; bağlantı kesilmez.

## Android uygulaması

`android/` altında NestOfNET'in mobil istemcisi var: dashboard, kapsam, profiller, günlükler
ve ayarlar telefonda; Windows tünelini yerel kontrol API'si üzerinden yönetir. Bağımsız bir
Android VPN'i değildir.

```powershell
powershell -ExecutionPolicy Bypass -File android\build.ps1 -Release
```

APK: `dist\android\NestOfNET-Mobile-1.0.0.apk`. PC'de **Ayarlar → Telefon → LAN erişimi**'ni
açıp adresi ve jetonu kopyalayın; telefonda Ayarlar'a girin. USB modunda
`adb reverse tcp:9098 tcp:9098` ve `127.0.0.1` kullanılır. Ayrıntı:
[android/README.md](android/README.md).

## Bilinen sınırlar

- **Kod imzalama yok** (bu sürümde istenmedi). Smart App Control / SmartScreen imzasız
  ikiliyi uyarabilir; tüm ikilileri imzalamak v3 dağıtım işidir.
- **MASQUE yok.** v2.0 Cable Engine'in WireGuard veri düzlemini kullanır. Cloudflare
  MASQUE'a geçiyor; MASQUE taşıması v2.1 araştırmasıdır. WARP engelliyse DPI çalışır.
- **.NET Framework 4.8** korunmuştur; .NET 10 geçişi ayrı bir sürüm kararıdır.
- **Kill switch uygulama düzeyindedir**; sistem DNS'i için WFP tabanlı DNS kilidi
  v2.1'dedir. `allApps` modunda tüm süreçleri bloklamak yerine yalnız bilinen yollar
  korunur.
- **Bağımsız Android tüneli yok.** `android/` altındaki uygulama Windows tünelinin mobil
  istemcisidir (dashboard, kapsam, profiller, günlükler, ayarlar). Telefonun kendi trafiğini
  taşımaz; VpnService tabanlı tünel ayrı bir sürüm kararıdır.
- İki otomatik yönlendirmeli TUN aynı anda çalışamaz; NestOfNET devralır.

## Geliştirme

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Smoke
powershell -ExecutionPolicy Bypass -File test\run-all.ps1
powershell -ExecutionPolicy Bypass -File test\perf.ps1
powershell -ExecutionPolicy Bypass -File android\build.ps1 -Release
powershell -ExecutionPolicy Bypass -File test\android-matrix.ps1
```

- `engine/src` — NestCore (C# 5, .NET Framework 4.8)
- `cable-engine/src` — MIT Cable Engine (WireGuard, TCP/UDP, DPI, DNS)
- `gui/src` — WPF arayüzü (runtime XAML)
- `build.ps1` — Cable Engine + motor + arayüz, gömülü ikililer
- `test/run-all.ps1` — sözleşme testleri
- `test/perf.ps1` — performans ölçümleri (selftest süreleri, GUI açılışı, AEAD,
  DNS önbellek/single-flight, `/v1/status` p95; `-Strict` eşik denetimi)

Lisans: MIT. Cable Engine MIT; wintun imzalı ikili izin verici lisansla dağıtılır.

