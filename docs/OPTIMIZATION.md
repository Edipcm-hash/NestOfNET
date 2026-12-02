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

## 4. Faz 2 — veri düzlemi ve UI sıcak yolu

1. **ProcessLookup (yapıldı)**
   - Her SYN'de tüm TCP owner tablosunu taramak yerine 250 ms'lik
     `List<TcpRow>` snapshot; bulunamazsa tek tazeleme. UDP için aynı yaklaşım.
   - Görsel/akış doğrulaması: kapsama eklenen `curl.exe` ile Discord API **200**.
2. **Cable TCP/socket**
   - `SocketEgress` 64 KB buffer'larını pool'la; kısa ömürlü bağlantılarda allocation azalt.
   - `TcpConnection` yeniden kullanılabilir buffer; 4 MB pencereyi bağlantı başına ayırma.
   - `NoDelay`, send/receive buffer ve `SIO_TCP_INFO` ayarlarını ölçerek uygula.
3. **DNS**
   - TTL cache boyutunu ve negatif cache'i sınırla; DoH bağlantısını keep-alive tut.
   - Aynı alan adı için eşzamanlı çözümlemeleri birleştir (single-flight).
4. **UI**
   - `ApplySnapshot` metinlerini değişmezse güncelleme; `RefreshNetworkUi` yalnız
     gerçek değişimde.
   - Log kuyruğunu artımlı oku (son offset), tüm dosyayı yeniden tarama.
   - Grafik çizimini 60 örnekte tut; kapalı sayfada render etme.
5. **Durum**
   - `Snapshot` için değişmeyen alt nesneleri (scope, browser, service) cache'le.
   - `ProcessesAlive` sonucunu 500 ms cache.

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
5. **Ölçüm otomasyonu**
   - `test/perf.ps1`: bağlantı süresi, status p95, CPU/RAM, throughput, RSS drift.
   - CI'da eşik kontrolleri (bağlantı < 10 sn, status < 5 ms).

## 6. Ölçüm komutları

```powershell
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
