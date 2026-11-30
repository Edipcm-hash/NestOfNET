# NestOfNET — with Cable Engine

[![release](https://img.shields.io/github/v/release/Edipcm-hash/NestOfNET)](https://github.com/Edipcm-hash/NestOfNET/releases/latest) [![license](https://img.shields.io/github/license/Edipcm-hash/NestOfNET)](LICENSE)

**[English](README.md)** | **Türkçe**

**Tek yuva, tüm bağlantılar.** WarpCord (Discord tüneli) ve NetCord (tarayıcı tüneli)
tek uygulamada birleşti: Discord, varsayılan tarayıcı ve eklediğin uygulamalar aynı
tünelden geçer; geri kalan her şey normal hattında kalır.

Windows 10/11 (64-bit), yönetici hakkı ve internet yeterli. **PowerShell motoru, Python
ve .NET SDK gerekmez.** Motor C# ile yazılmış kalıcı bir gözcü süreçtir.

![Genel Bakış](docs/ui-dashboard.png)

## Neden yeni bir uygulama?

Eski iki uygulama aynı işi iki farklı yerde yapıyordu: WarpCord yalnızca Discord'u,
NetCord yalnızca tarayıcıyı tünelliyordu; ikisi aynı anda çalışamıyordu. NestOfNET bunları
tek kapsam modelinde birleştirir ve kontrol düzlemini baştan yazar:

- **Tek tık, tek tünel** — Discord + tarayıcı + istediğin uygulamalar; çakışan görev yok.
- **NestCore** — PowerShell yerine derlenmiş C# motor; 1 saniyelik canlı durum, süreç
  gözcüsü, otomatik yeniden başlatma ve WARP→DPI yedekleme.
- **Yeni arayüz** — eski terminal temaları değil: aurora renkleri, cam kartlar, çizilen
  durum orbu, canlı trafik grafiği, komut paleti ve beş sayfa.
- **Tek kurulum, tek veri** — `C:\ProgramData\NestOfNET`; WarpCord/NetCord verileri
  okunur, bağlanırken görevleri duraklatılır, kesince geri açılır; hiçbiri silinmez.

## Hızlı başlangıç
**[English](README.md)** | **Türkçe**


**Hazır ikili:** [NestOfNET.exe](https://github.com/Edipcm-hash/NestOfNET/releases/latest/download/NestOfNET.exe) · [tek dosyalık zip](https://github.com/Edipcm-hash/NestOfNET/releases/latest/download/NestOfNET-1.0.0-win64.zip)


1. `dist\NestOfNET.exe` dosyasını aç (veya `NestOfNET.bat`).
2. **Kur ve Bağlan**'a bas, UAC'ı onayla. Motor ikilileri hazırlar, ücretsiz WARP
   cihazını kaydeder (veya eski kurulumdan devralır), uçları sınar ve çalışan modu seçer.
3. Discord'u ve tarayıcı sekmelerini yenile (**Ctrl+F5**).
4. Durdurmak için **Bağlantıyı Kes**. Kurulum yerinde kalır; tek tıkla geri açılır.

| Ne | Dosya |
|---|---|
| Arayüz + tek tık | `dist\NestOfNET.exe` |
| Motor (konsol) | `dist\NestOfNET.Engine.exe` |
| Durum / Onar / Kaldır | `durum.bat` / `onar.bat` / `kaldir.bat` |
| Tarayıcı tespiti | `tespit.bat` |

## Arayüz

| Kapsam | Ağ |
|---|---|
| ![Kapsam](docs/ui-scope.png) | ![Ağ](docs/ui-network.png) |

| Günlük | Ayarlar |
|---|---|
| ![Günlük](docs/ui-logs.png) | ![Ayarlar](docs/ui-settings.png) |

- **Genel Bakış** — durum orbu, tek düğme, gecikme/indirme/yükleme/çıkış IP, 60 saniyelik
  trafik grafiği, sağlayıcı, kapsam özeti ve canlı olay zaman çizgisi.
- **Kapsam** — Discord, varsayılan tarayıcı (gerçek simgesiyle) ve özel uygulamalar;
  tek tek aç/kapat, dosyadan uygulama ekle, tarayıcıyı yeniden tespit et, tümünü tünelle.
- **Ağ** — Otomatik/WARP/DPI modu, uç testi, TUN/DNS/parçalayıcı bilgileri, tanılama.
- **Günlük** — Motor / Tünel / Parçalayıcı / Koruyucu sekmeleri, arama, kopyala, temizle.
- **Ayarlar** — dil (Türkçe/English), açılışta bağlan, otomatik yedek motor, tepsi,
  bildirimler, kısayol, veri klasörü, sayaç sıfırlama, tanı paketi, güncelleme denetimi.

`Ctrl+K` komut paleti, `Ctrl+,` ayarlar, `F5` yenileme. Tepsi simgesi durum rengini taşır;
pencere kapatılınca tepsiye iner (ayarlardan kapatılabilir).

## İki motor, tek kapsam

| Mod | Ne zaman | IP gizlenir | Kapsam |
|---|---|---|---|
| `warp` | Cloudflare WARP TLS taşıyorsa | Evet | Seçili süreçlerin TCP + UDP trafiği |
| `dpi` | WARP engelliyse (Superonline vb.) | Hayır | Seçili süreçlerin TCP trafiği; TLS ClientHello parçalanır |
| `auto` | Varsayılan | Duruma göre | Uçlar gerçekten TLS taşıyor mu diye ölçer, taşımıyorsa DPI'a düşer |

DPI modu TLS el sıkışmasını birden çok TLS kaydına böler (RFC 8446 izin verir); DPI
`discord.com`u tek kayıtta göremez. Sürücü gerekmez, IP gizlenmez. QUIC (UDP/443) proxy'den
geçemediği için reddedilir; tarayıcı otomatik TCP'ye düşer.

WARP modunda motorun kendi gecikme/IP ölçümü de tünelden geçer: `diag-in` adlı loopback
mixed inbound, tünel içi DoH ile çözümleme yapar; zehirli sistem DNS'i sağlıklı tüneli
bozuk göstermez.

## Motor (NestCore)

```
NestOfNET.Engine.exe --host
  ├─ kontrol API 127.0.0.1:9098  (yalnız loopback, jetonlu)
  ├─ sing-box 1.14.4             (TUN + WireGuard / frag)
  ├─ parçalayıcı (aynı exe --frag)
  ├─ 2 sn gözcü: süreç/TUN/DNS/API, yeniden başlatma, WARP→DPI yedekleme
  ├─ Clash API: canlı trafik, süreç bazlı ilk 5
  └─ state.json + events.jsonl + stats.json
```

| Eski uygulamalar | NestOfNET |
|---|---|
| PowerShell 5.1, her işlemde yeni süreç | derlenmiş C# motor, tek kalıcı host |
| durum için `status.ps1` (~300–900 ms) | HTTP `/v1/status` (< 5 ms) |
| her işlemde UAC | UAC yalnız kurulumda; sonrası host komutu |
| 5 dakikalık zamanlanmış onarım | 2 saniyelik gözcü + 5 dakikalık guard |
| `warp-frag.exe` kurulumda derlenir | parçalayıcı motorun içinde, derleme yok |

Zamanlanmış görevler: `NestOfNETHost` (açılışta SYSTEM), `NestOfNETGuard` (5 dakikada bir).
Görevler silinmeden önce WarpCord (`DiscordOnlyTunnel`, `WarpCordFrag`, `WarpCordHeal`) ve
NetCord (`NetCordTunnel`, `NetCordFrag`, `NetCordHeal`) görevleri duraklatılır; kesme ve
kaldırmada geri açılır. Eski veri klasörlerine dokunulmaz.

Ayrıntılı sözleşme: [ARCHITECTURE.md](ARCHITECTURE.md).

## Komut satırı

```bat
NestOfNET.exe                                  :: arayüz
NestOfNET.exe --render ui.png --page dashboard --demo
NestOfNET.exe --smoke | --selftest
NestOfNET.exe --exec status|connect|disconnect|repair

NestOfNET.Engine.exe --connect --mode auto|warp|dpi [--dry-run]
NestOfNET.Engine.exe --disconnect|--repair|--status|--uninstall [--json]
NestOfNET.Engine.exe --detect [--json] | --diagnose [--json] | --test-endpoints
NestOfNET.Engine.exe --selftest | --version
```

Çıkış kodları: `0` ok · `2` kullanım · `3` yönetici · `4` tarayıcı yok · `5` indirme ·
`6` config · `7` çalışma zamanı · `8` zaten çalışıyor · `9` kurulu değil.

Kontrol API'si (GUI ve otomasyon için):

| | |
|---|---|
| `GET /v1/status` | tam durum anlık görüntüsü |
| `GET /v1/scope` | düzenlenebilir kapsam |
| `GET /v1/traffic` | 60 saniyelik trafik örnekleri |
| `GET /v1/events?after=N` | olay akışı |
| `GET /v1/logs?name=host\|tunnel\|frag\|guard` | günlük kuyruğu |
| `POST /v1/command` | connect / disconnect / repair / set-mode / set-scope / diagnose / test-endpoints / clear-stats / set-settings / shutdown |

## Doğrulama

Bu makinede (Windows 11 25H2, Brave, Türk Telekom hattı):

- Motor `--selftest`: **72/72** (JSON, X25519 RFC 7748 vektörü, kapsam, config, TLS
  parçalama, uç sıralama, ayarlar).
- Arayüz `--selftest`: **29/29**; duman testi: **0**.
- `--connect --mode dpi`: TUN `NestOfNET` Up, Discord API tünel içinden **~90 ms**, çıkış
  IP gerçek hat (DPI IP gizlemez).
- `--connect --mode auto`: WARP ucu **162.159.192.2:2408**, Discord **78 ms**, çıkış IP
  **104.28.249.207** (Cloudflare), WARP hesabı eski kurulumdan devralındı.
- Gözcü testi: `sing-box` süreci öldürüldü → 1 saniye içinde yeniden başlatıldı, tünel
  **connected/healthy** kaldı, `events.jsonl`'a onarım yazıldı.
- WarpCord görevleri bağlanırken `Disabled`, kesme/kaldırmada yeniden `Running` oldu.

## Dosyalar

| Dosya | Görev |
|---|---|
| `dist\NestOfNET.exe` | Arayüz — tek dosya, motoru içinde taşır |
| `dist\NestOfNET.Engine.exe` | NestCore konsol motoru |
| `engine\src\*.cs` | Motor: JSON, X25519/WARP, kapsam, config, supervisor, frag, tanılama |
| `gui\src\*.cs`, `*.xaml` | WPF arayüzü (runtime XAML, özel çizim denetimleri) |
| `build.ps1` | Derleme + selftest + duman + render |
| `test\` | Sözleşme/regresyon testleri (PowerShell) |
| `docs\` | Ekran görüntüleri |

Kurulumun sisteme dokunduğu yerler: `C:\ProgramData\NestOfNET` (ikililer, config, loglar),
`NestOfNETHost` ve `NestOfNETGuard` görevleri, `NestOfNET` TUN adaptörü ve güvenlik duvarı
izinleri. Sistem DNS'i değiştirilmez (DPI modunda tünel içi DoH kullanılır).

## Derleme

Windows ile gelen C# derleyicisi yeterlidir (imzalama: `build.ps1 -Certificate ...`):

```bat
powershell -ExecutionPolicy Bypass -File build.ps1 -Smoke
powershell -ExecutionPolicy Bypass -File build.ps1 -Render docs
```

## Sınırlar

- Smart App Control imzasız `sing-box.exe`/motoru engelleyebilir; kalıcı çözüm imzalamaktır.
- DPI modu IP gizlemez; WARP çıkışı Cloudflare'dir ve bazı servisler bu IP'yi reddedebilir.
- Varsayılan tarayıcı değişirse yeniden tespit etmek gerekir.
- Aynı anda iki otomatik yönlendirmeli TUN çalışamaz; NestOfNET eski uygulamaları devralır.

## Sorumluluk reddi

Kendi kullanımın için geliştirildi; kendi riskinle ve bulunduğun yerin yasalarına uygun
kullan. Discord, Cloudflare veya Brave/Google/Mozilla ile bağlantılı değildir. WARP ücretsiz
bir Cloudflare servisidir, çalışma garantisi yoktur. MIT lisanslı.






