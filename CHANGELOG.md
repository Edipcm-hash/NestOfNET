# Değişiklik günlüğü

## v2.1 — performans + tamamen kapat

- **Tamamen Kapat ve Sıfırla** (Ayarlar → Tehlikeli Bölge): servis, TUN adaptörü,
  rotalar, güvenlik duvarı/kill switch kuralları, görevler ve tüm NestOfNET verileri
  silinir; WarpCord/NetCord görevleri geri açılır. Uygulama klasörü korunur.
- **Performans**: WARP negatif cache, 1 uç/6 sn auto probe, TUN/status/leak cache,
  250 ms process-owner snapshot, 1,5 sn UI poll, gizli pencerede 5 sn poll.
- **Grafik**: pürüzsüz çift seri, gradyan alan, güzel sayı ekseni, zaman etiketleri,
  hover crosshair/tooltip.
- **Log**: 4 MB rotasyon, events trim.
- Doğrulama: 34/34 sözleşme testi; canlı purge sonrası veri/servis/TUN/firewall temiz,
  Wi-Fi varsayılan rotası ve internet geri döndü.

## v2.0.0 — servis, profiller, kill switch

- **Windows servisi**: `NestOfNET` SCM servisi, otomatik başlangıç ve 5/15/30 sn
  kademeli kurtarma; Görev Zamanlayıcı yalnız yedek.
- **Kill switch**: kapsam yolları Windows Firewall ile bloklanır; tünel sağlıklıyken
  kurallar kaldırılır, servis açılışında erken koruma uygulanır.
- **Profiller**: adlandırılmış kapsam profilleri, Wi-Fi SSID ve saat aralığına göre
  otomatik geçiş, canlı profil değiştirme.
- **Kalıcı istatistik**: günlük ve uygulama bazlı toplamlar, `/v1/stats`.
- **Uç hafızası**: ağ başına EWMA gecikmesi ve başarı sayısı, `/v1/endpoints`.
- **Kendi kendine yeterli dağıtım**: `cable.exe` ve `wintun.dll` motorun içine gömüldü;
  ilk kurulumda ikili indirilmez.
- **Arayüz**: Profiller sayfası, kill switch anahtarı, servis durumu, 7 günlük özet,
  Türkçe/İngilizce güncel metinler; sürüm 2.0.0.
- **Kurulum**: `install.ps1` / `uninstall.ps1`; servis + Başlat menüsü kısayolu.
- Bilinen sınırlar: kod imzalama yok, MASQUE yok, .NET Framework 4.8, uygulama düzeyi
  kill switch.

## v1.0-C.E — Cable Engine veri düzlemi

- Veri düzlemi **sing-box'tan Cable Engine'e** taşındı (cable.exe --host).
- config.json, sing-box check, Clash API (9099) ve 33 MB'lık motor indirmesi kaldırıldı;
  motor uygulamayla birlikte gelir.
- Uç sınaması artık cable.exe --probe --json ile süreç doğurmadan yapılıyor.
- Sağlık/gecikme/trafik /v1/status JSON'undan; TUN adı ve adaptör adı (NestOfNET) korunuyor.
- Doğrulama: motor selftest 72/72, arayüz duman testi 0, canlı Discord [READY],
  tünel açılışı 14-18 ms gecikme.
## NestOfNET 1.0.0 — birleşik sürüm

WarpCord ve NetCord tek uygulamada birleşti. Yeni ad: **NestOfNET**.

### Yeni motor (NestCore)

- PowerShell motoru tamamen kaldırıldı; motor derlenmiş `NestOfNET.Engine.exe`.
- Kalıcı **host** süreci: sing-box + parçalayıcıyı kendi yönetir, 2 saniyede bir denetler,
  düşen süreci yeniden başlatır, WARP trafik taşımıyorsa DPI'ya geçer.
- **Kontrol API'si** `127.0.0.1:9098`: durum < 5 ms, jetonlu, yalnız loopback.
- **UAC bir kez**: kurulumdan sonra bağlan/kes/onar işlemleri host komutudur.
- **Tek parçalayıcı**: `NestOfNET.Engine.exe --frag`; kurulumda C# derlemesi yok.
- **Tünel içi tanılama**: loopback `diag-in` inbound, DoH ile çözümleme, doğru gecikme ve
  çıkış IP'si; zehirli DNS sağlıklı tüneli bozuk göstermez.
- **Kapsam motoru**: Discord + tarayıcı + özel uygulamalar tek config'de; regex'ler
  motorda üretilir, dosyadan gelen regex çalıştırılmaz.
- **Devralma**: WarpCord/NetCord görevleri duraklatılır (silinmez), kesme/kaldırmada geri
  açılır; WARP hesabı eski `account.json`'dan okunur.
- **Gözcü**: `sing-box` öldürülünce 1 saniyede yeniden başlar; `events.jsonl`'a yazar.
- **Dayanıklılık**: komut sürerken watchdog atlanır; yarım kalan yeniden başlatma yok.

### Yeni arayüz

- Eski siyah-beyaz terminal teması yerine **aurora** teması: gece mavisi zemin, mint/iris/
  violet vurgular, cam kartlar, 16 px köşeler, özel çizilen durum orbu.
- Beş sayfa: **Genel Bakış / Kapsam / Ağ / Günlük / Ayarlar** (+ Hakkında).
- Canlı 60 saniyelik çift serili trafik grafiği, gecikme/indirme/yükleme/çıkış IP kartları.
- Kapsam sayfası: tarayıcının gerçek simgesi, Discord, özel uygulama ekleme/çıkarma,
  tümünü tünelleme ve kural önizlemesi.
- Ağ sayfası: mod seçici, uç testi tablosu, TUN/DNS/parçalayıcı bilgileri, tanılama.
- Günlük: dört sekme, arama, renk kodlama, kopyala/temizle.
- Ayarlar: TR/EN, açılışta bağlan, otomatik yedek motor, tepsi, bildirim, kısayol, tanı
  paketi, güncelleme denetimi.
- **Ctrl+K** komut paleti, **Ctrl+,** ayarlar, **F5** yenileme, tepsi menüsü.
- `--render` ile ekran görüntüsü, `--smoke` ve `--selftest` ile doğrulama.

### Doğrulama

- Motor `--selftest` **72/72**, arayüz `--selftest` **29/29**, duman testi **0**.
- DPI canlı: Discord **~90 ms**, TUN Up, IP gerçek hat.
- WARP canlı: uç **162.159.192.2:2408**, Discord **78 ms**, çıkış IP
  **104.28.249.207** (Cloudflare).
- Gözcü: `sing-box` öldürüldü → otomatik onarım, tünel sağlıklı kaldı.
- WarpCord görevleri devralındı/geri açıldı; eski veriler korundu.

### Bilinen sınırlar

- Smart App Control imzasız `sing-box.exe`/motoru engelleyebilir.
- DPI modu IP gizlemez.
- İki otomatik yönlendirmeli TUN aynı anda çalışamaz; NestOfNET devralır.


