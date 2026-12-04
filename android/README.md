# NestOfNET Mobile (Android)

NestOfNET'in Android istemcisi. **Windows motorunu yönetir**: aynı dashboard, kapsam,
profiller, günlükler ve ayarlar telefonda; tünel, Cable Engine ile PC'de çalışmaya devam eder.

> Bu sürüm bağımsız bir Android VPN'i değildir. Telefonun kendi trafiğini tünellemek,
> Android'de VpnService + kendi TCP/IP yığını + DPI/WARP taşıması gerektirir ve ayrı bir
> sürüm kararıdır. v1'in kapsamı PC'deki tüneli cihazdan yönetmektir.

![NestOfNET Mobile](../docs/android/demo-wyrm36.png)

## Test matrisi

Son koşu (`test\android-matrix.ps1`, 8 enstrumantasyon testi + 26 birim testi):

| AVD | Android | Ekran | Sonuç |
|---|---|---:|---|
| nest24 | 7.0 (API 24) | telefon | 8/8 |
| nest30 | 11 (API 30) | telefon | 8/8 |
| nest34 | 14 (API 34) | telefon | 8/8 |
| nest35 | 15 (API 35) | telefon | 8/8 |
| nesttab35 | 15 (API 35) | tablet | 8/8 |
| wyrm36 | 16 (API 36) | telefon | 8/8 |

Ayrıntı ve ekran görüntüleri: [matrix.md](../docs/android/matrix.md),
`..\docs\android\`. Fiziksel cihaz adımları: [PHYSICAL-TEST.md](PHYSICAL-TEST.md).

## Özellikler

- **Genel Bakış** — durum orbu, bağlan/kes, onar/yeniden, gecikme, indirme/yükleme, çıkış IP,
  60 saniyelik trafik grafiği, bağlantı ayrıntıları, kapsam çipleri, son olaylar.
- **Kapsam** — tüm uygulamalar anahtarı, Discord/tarayıcı/özel profil anahtarları, mod seçimi
  (Otomatik/WARP/DPI). Kural listesi PC'den gelir, telefon yalnız açar/kapatır.
- **Profiller** — listele, aktif profili değiştir, mevcut kapsamı yeni profil olarak kaydet,
  uzun basıp sil.
- **Günlük** — Motor / Tünel / Parçalayıcı / Koruyucu sekmeleri, arama, kopyalama, 2 sn'de
  bir yenileme.
- **Ayarlar** — PC adresi, port, erişim jetonu, bağlantı testi, TR/EN, yenileme aralığı,
  demo modu, sürüm bilgisi.
- **Demo modu** — PC olmadan tüm arayüzü örnek verilerle gösterir (ekran görüntüleri/testler).

## Gereksinimler

- Android 7.0 (API 24) veya üzeri.
- PC'de NestOfNET 2.x servisi/motoru çalışıyor olmalı.
- Aynı yerel ağ **veya** USB hata ayıklama (adb reverse).

## Kurulum

### 1. APK

```powershell
powershell -ExecutionPolicy Bypass -File android\build.ps1 -Release
```

Çıktılar:

| Dosya | Ne |
|---|---|
| `dist\android\NestOfNET-Mobile-1.0.0-debug.apk` | hata ayıklama imzalı, test için |
| `dist\android\NestOfNET-Mobile-1.0.0.apk` | sürüm APK'sı (şimdilik debug anahtarıyla imzalı) |

APK'yı telefona kopyalayıp kurun (bilinmeyen kaynaklara izin verin).

### 2. PC'de LAN erişimi

1. NestOfNET → **Ayarlar → Telefon** kartını açın.
2. **LAN erişimi** anahtarını açın. Motor kontrol dinleyicisini yerinde yeniden başlatır;
   tünel kesilmez.
3. Kartta görünen `http://<pc-ip>:9098` adresini ve **jetonu** kopyalayın.
4. Windows güvenlik duvarı yalnız **özel ağ** profilinde 9098/TCP'ye izin verir.

### 3. Telefonda bağlan

1. NestOfNET Mobile → **Ayarlar**.
2. **PC adresi**: karttaki IP (örn. `192.168.1.20`), **Port**: `9098`.
3. **Erişim jetonu**: PC'deki jeton (Ayarlar → Telefon → Jetonu kopyala).
4. **Bağlantıyı sına** → "PC yanıt veriyor".
5. **Genel Bakış**'a dön; durum ve trafik akar.

### USB ile (geliştirici)

Telefonda USB hata ayıklama açıkken:

```powershell
adb reverse tcp:9098 tcp:9098
```

Telefonda adres `127.0.0.1`, port `9098`, jeton aynı. Kablo çıkınca tünel erişimi biter.

## Güvenlik

- Kontrol API'si jeton ister (`X-Nest-Token`); jeton her motor başlangıcında yenilenir.
- LAN modunda trafik HTTP'dir (TLS yok). Yalnız güvendiğiniz özel ağlarda açın; genel Wi-Fi'da
  kapatın. Jetonu paylaşmayın.
- Telefon uygulaması hiçbir veriyi buluta göndermez; yalnız PC'ye bağlanır.
- LAN erişimi kapatıldığında dinleyici loopback'e döner ve güvenlik duvarı kuralı silinir.

## Geliştirme

```powershell
# Debug + sürüm APK, dist\android altına
powershell -ExecutionPolicy Bypass -File android\build.ps1 -Release

# Birim + enstrumantasyon testleri (bağlı cihaz/emülatör)
powershell -ExecutionPolicy Bypass -File android\build.ps1 -Test

# Cihaz matrisi: API 24/30/34/35/36 + tablet, ekran görüntüleri
powershell -ExecutionPolicy Bypass -File test\android-matrix.ps1
```

Gereksinimler: JDK 17+, Android SDK (platform 36, build-tools 35+). Gradle wrapper depoyla
gelir; `android\local.properties` betik tarafından yazılır.

### Yapı

```
android/
  app/src/main/java/com/nestofnet/mobile/
    MainActivity.java        tek ekran, sayfalar, zamanlayıcı, komutlar
    net/EngineClient.java    HTTP istemcisi (jeton, JSON, komutlar)
    model/                   Snapshot, ScopeConfig, ProfilesInfo, EventItem, TrafficSample
    data/Prefs.java          bağlantı/dil/aralık/demo
    data/DemoData.java       PC'siz örnek motor
    ui/StatusOrbView.java    durum orbu
    ui/TrafficGraphView.java iki serili trafik grafiği
  app/src/test/              26 birim testi
  app/src/androidTest/       8 enstrumantasyon testi (demo + sahte motor)
```

### Testler

- **Birim (JVM)**: biçimlendirme, Snapshot/Scope/Profiles ayrıştırma, URL normalizasyonu,
  demo motoru durum geçişleri.
- **Enstrumantasyon**: demo modunda beş sayfa, dil değişimi, döndürme, kapsam anahtarı;
  cihaz üzerinde sahte HTTP motoruyla gerçek bağlantı, `disconnect`/`connect`/`set-scope`
  komutları ve 401 jeton hatası.
- **Matris**: `test\android-matrix.ps1` her AVD'de testleri koşar, sonucu
  `android\build\reports\matrix.md` dosyasına ve `docs\android\` ekran görüntülerine yazar.

## Bilinen sınırlar (v1)

- Telefonun kendi trafiği tünellenmez; uygulama PC'deki tüneli yönetir.
- LAN modu düz HTTP + jeton; TLS/kısa ömürlü eşleştirme kodu sonraki sürümde.
- Özel uygulama ekleme PC arayüzünden yapılır; telefonda yalnız aç/kapat.
- Otomatik SSID/saat kuralı düzenleme telefonda yok (profiller arasında geçiş var).
- Play Store dağıtımı ve kod imzalama bu sürümün dışında.
