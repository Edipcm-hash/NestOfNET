# NestOfNET 2.x — performans optimizasyonu yol haritası

Bu belge ölçülebilir hedefleri ve sırayı tanımlar. Ölçümler Windows 11 25H2,
.NET Framework 4.8, Cable Engine, DPI modu, servis + WPF arayüzü üzerinde alınmıştır.

## 1. Başlangıç ölçümleri (v2.0.0, 2026-12-03)

| Metrik | Ölçüm | Not |
|---|---:|---|
| İlk auto bağlantı (servis kurulumu dahil) | **15,2 sn** | WARP 20 sn probe + DPI fallback |
| Servis start → tünel hazır | **~7 sn** | 20 sn WARP probe'un kısaltılmış hali |
| Önbellekli auto bağlantı | **6,1 sn** | Negatif WARP cache sonrası |
| `/v1/status` ortalama | **14,1 ms** | 30 çağrı, PowerShell istemci dahil |
| `/v1/status` p95 / max | **~49 ms** | İlk JIT + TUN sayaçları |
| Motor boşta CPU | **%0,62** (tek çekirdek) | 10 sn örnek |
| Cable Engine boşta CPU | **%0** | 10 sn örnek |
| Motor / Cable RAM | **45,7 / 44,8 MB** | Working set |
| GUI açılış | **0,48 sn** | Process start → pencere |
| GUI boşta CPU / RAM | **%0,62 / 105 MB** | Görünür pencere |
| Sözleşme testleri | **34/34** | |

## 2. Hedefler

| Alan | Hedef |
|---|---|
| Bağlantı | Önbellekli auto **< 5 sn**, ilk auto **< 10 sn**, elle WARP < 25 sn |
| Durum API | ortalama **< 3 ms**, p95 **< 5 ms** (engine içi) |
| CPU | motor boşta **< %0,5**, GUI görünür **< %0,5**, gizli **< %0,1** |
| RAM | motor + Cable **< 90 MB**, GUI **< 100 MB**, toplam **< 190 MB** |
| Ağ | DPI throughput **+%15** veya aynı hızda CPU **-%15** |
| Kararlılık | 24 saat soak: RSS artışı **< %10**, GDI/handle sızıntısı yok |
| Log | tek dosya **< 4 MB**, otomatik rotasyon |

## 3. Faz 1 — bağlantı ve boşta maliyet (bu sürümde yapıldı)

1. **Negatif WARP cache**
   - `endpoints.json` içine `warpBlockedNetwork` / `warpBlockedAt`.
   - Auto modda aynı ağda 20 dk içinde WARP başarısızsa probe atlanır, doğrudan DPI.
   - Elle WARP seçimi ve “Uçları test et” probe'u yine çalışır; başarı cache'i temizler.
2. **Auto probe bütçesi**
   - Auto: 1 uç / 6 sn. Elle WARP: 4 uç / 20 sn.
   - İlk auto probe 15 sn → 5 sn; sonraki bağlantılar probe'suz.
3. **Servis açılış gecikmesi**
   - Boot auto-connect beklemesi 6 sn → **2 sn**; başarısız denemede 3 sn arayla 3 deneme.
4. **Durum yolu**
   - TUN `present/bytes` tek adapter sorgusunda ve 900 ms cache.
   - `EndpointCache` ve `LeakGuard.Status` disk okumak yerine bellekte.
   - `state.json` yazımı 2 sn → **5 sn**.
5. **UI**
   - Görünmez pencerede poll 1 sn → **5 sn**.
   - `/v1/traffic` her poll yerine **2 poll'de bir**.
   - Kapsam çipleri yalnız imza değişince yeniden kurulur.
   - 7 günlük özet 4 sn → **15 sn** cache.
6. **Log/disk**
   - 4 MB üzeri loglar `.1` olarak rotasyon.
   - `events.jsonl` 1000 satır üzerinde son 500'e indirilir.

**Faz 1 sonucu:** önbellekli bağlantı **6,2 sn**, `/v1/status` ortalama **1,3 ms**,
motor boşta **%0,62**, GUI görünür **%0,47**, GUI gizli **%0**, GUI açılış **0,35 sn**.

## 4. Faz 2 — veri düzlemi ve UI sıcak yolu (tamamlandı)

1. **ProcessLookup (yapıldı)**
   - Her SYN'de tüm TCP owner tablosunu taramak yerine 250 ms'lik snapshot; bulunamazsa
     tek tazeleme. UDP için aynı yaklaşım.
   - 2026-12-04: snapshot artık `Dictionary<long,int>` indeksidir. 4-tuple tek `long` anahtara
     paketlenir; arama tablo boyutundan bağımsız O(1). Görsel/akış doğrulaması: kapsama
     eklenen `curl.exe` ile Discord API **200**.
2. **Cable TCP/socket (yapıldı)**
   - `TcpConnection` bağlantı başına yerel/uzak adres baytlarını bir kez alır; her segment ve
     her ACK'de iki `GetAddressBytes` dizisi oluşmaz (`TcpWire.Build` bayt aşırı yüklemesi).
   - ISN üretimi tek paylaşılan CSPRNG'ye taşındı; bağlantı başına yeni RNG nesnesi yok.
   - IPv4 kimlik sayaçları kilit yerine `Interlocked`; `Ipv4.TryParse` adresleri bayt dizisi
     kopyalamadan kurar.
   - 64 KB soket tamponlarının pool'lanması, Splitter'ın aynı diziyi kuyruğa alması
     nedeniyle güvenli değil; yaşam döngüsü sahipliği netleşene kadar ertelendi.
3. **DNS (yapıldı)**
   - Tek uçuş (single-flight): aynı ad için eşzamanlı sorgular tek DoH isteğine birleşir.
   - Sınırlı önbellek: 512 kayıt; süresi geçenler, sonra en yakın bitenler atılır (tümünü
     `Clear` eden eski davranış kaldırıldı).
   - Negatif önbellek (5 sn): DoH hatasında aynı ad tekrar tekrar sorulmaz.
   - `ServicePoint.ConnectionLimit` sunucu başına 16; varsayılan 2 bağlantı sınırı paralel
     sayfa yüklemesini kuyruğa sokuyordu.
   - `cable.exe --dns-test <ad> --repeat N --parallel M [--cold]` ile ölçülür.
4. **UI (yapıldı)**
   - `ApplySnapshot` yalnız değişen metni atar (`SetText`), durum fırçaları bir kez üretilip
     dondurulur; her 1,5 sn'de onlarca `TextBlock` yeniden ölçülmez.
   - Trafik grafiği veri özeti değişmediyse yeniden çizilmez (`TrafficGraph.SetData`).
   - Günlük okuyucu son offset'ten artımlı okur (`LogTailReader`); görünüm yalnız yeni
     satırlar için paragraf ekler, 800 satırda kırpar. Renk fırçaları önbellekli.
   - `RefreshNetworkUi` de aynı `SetText` kapısından geçer.
5. **Durum (yapıldı)**
   - `TunnelRuntime.ProcessesAlive` 1 sn önbellekli; watchdog `fresh: true` ile her saniye
     tazeler. `/v1/status`, tanılama ve watchdog aynı saniyede Cable Engine'e üç kez
     sormaz.

**Faz 2 sonucu (2026-12-04, bu makine):**

| Metrik | Ölçüm | Not |
|---|---:|---|
| DNS soğuk seri (50 × 10 paralel) | **49 isabet / 1 DoH / 9 birleşme** | `--dns-test --cold`; single-flight |
| DNS sıcak isabet | **~0,01 ms** | önbellek yolu |
| DNS soğuk tur (duvar) | **41-44 ms** | 50 sorgu, 1 TLS oturumu |
| Cable Engine selftest | **0,11 s** | 51/51 |
| NestCore selftest | **0,09 s** | 72/72 |
| Arayüz `--smoke` açılış | **1,02 s** | süreç başlangıcı dahil |
| Cable AEAD | **1020 Mbit/s** | `--bench --seconds 2` |
| `/v1/status` (HttpClient) | **0,41 ms ort · 0,69 ms p95** | kurulu servis (önceki derleme); `perf.ps1` yeni derlemede yineler |
| Sözleşme testleri | **35/35** | Cable selftest dahil edildi |

Ölçüm betiği: `test/perf.ps1` (eşik denetimi için `-Strict`).


## 5. Faz 3 — ölçüm, ağ ve dayanıklılık

1. **Throughput/latency test düzeneği**
   - 10 MB indirme, 2 MB yükleme, 20 ardışık TLS bağlantısı; DPI ve WARP ayrı.
   - Aynı test direct hattında baseline; `rx/tx`, CPU, RTT, yeniden bağlanma.
2. **UDP/QUIC**
   - Discord voice/QUIC için DPI'da direct fallback politikası; paket kaybı ölçümü.
3. **Dayanıklılık**
   - 24 saat soak: 500 eşzamanlı bağlantı, periyodik ağ değişimi, uyku/uyanma.
   - Servis kill/restart, stale TUN/cable temizliği, kill switch geri alma.
4. **Güç**
   - Gizli tepside probe sıklığını düşür; pil/metered ağda otomatik profil.
5. **Ölçüm otomasyonu (kısmen yapıldı)**
   - `test/perf.ps1`: ikili boyutları, selftest süreleri, GUI açılışı, AEAD, DNS
     önbellek/single-flight ve canlı `/v1/status` p95'i ölçer; `-Strict` eşik denetimi.
   - Henüz yok: 10 MB indirme/yükleme, 24 saat soak, RSS drift, bağlantı süresi ölçümü.
   - CI'da eşik kontrolleri (bağlantı < 10 sn, status < 5 ms) `-Strict` ile hazır.

## 6. Ölçüm komutları

```powershell
# Tüm performans ölçümleri (eşik denetimiyle)
powershell -ExecutionPolicy Bypass -File test\perf.ps1 -Strict

# DNS önbellek / single-flight (soğuk ve sıcak)
dist\cable.exe --dns-test discord.com --repeat 50 --parallel 10 --cold
dist\cable.exe --dns-test discord.com --repeat 50 --parallel 1

# Bağlantı süresi (servis start → connected)
$sw=[Diagnostics.Stopwatch]::StartNew()
Start-Service NestOfNET
# ... /v1/status connected olana kadar poll ...
$sw.Elapsed.TotalSeconds

# Durum gecikmesi
1..30 | % { (Measure-Command { Invoke-RestMethod http://127.0.0.1:9098/v1/status -Headers $h }).TotalMilliseconds }

# CPU (10 sn)
$p=Get-Process NestOfNET.Engine; $c=$p.CPU; Start-Sleep 10; $p.Refresh()
($p.CPU-$c)/10*100
```

## 7. Riskler

- WARP negatif cache yanlış negatif verebilir → TTL 20 dk, elle WARP/test ile temizlenir.
- Auto tek uç probe'u, ilk uç down ise WARP'ı kaçırabilir → elle test ve 20 dk TTL.
- ProcessLookup snapshot, yeni bağlantıyı 200 ms kaçırabilir → bulunamazsa tazeleme.
- UI cache, dışarıdan gelen kapsam değişikliğini 1 poll geciktirebilir → imza tabanlı.
- Log rotasyonu, açık dosya tutan okuyucuyu etkileyebilir → yalnız startup'ta.
- DNS negatif cache 5 sn: geçici bir DoH hatası kısa süre SERVFAIL üretir; süre bilinçli
  olarak kısa tutuldu ve başarılı sorgu kaydı hemen değiştirir.
- Single-flight bekleyeni 8 sn sonra vazgeçer; DoH erişimi yoksa sorgu yine başarısız olur.
- Log artımlı okuyucu yarım satırı tüketmez; dosya döndürülürse (shrink) baştan okur.
- `ProcessesAlive` 1 sn önbelleği: Cable Engine ölümü en fazla 1 sn geç görülür; watchdog
  her saniye taze sorgular.
