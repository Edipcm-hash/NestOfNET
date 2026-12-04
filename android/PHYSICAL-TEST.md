# Fiziksel cihaz test listesi (v1)

Bu liste, emülatör matrisinin kapsamadığı gerçek donanım farklarını (üretici ROM'u, ekran
kesiti, pil optimizasyonu, Wi-Fi davranışı) doğrulamak için kullanılır. Her cihazda aşağıdaki
adımlar işaretlenir; bir adım başarısızsa cihaz modeli + Android sürümü ile birlikte not edilir.

## Hazırlık

- [ ] `dist\android\NestOfNET-Mobile-1.0.0.apk` kuruldu, uygulama açılıyor.
- [ ] PC'de NestOfNET motoru çalışıyor; Ayarlar → Telefon → LAN erişimi açık.
- [ ] Telefon ve PC aynı Wi-Fi ağında; PC IP'si ve jeton telefonda Ayarlar'a girildi.
- [ ] **Bağlantıyı sına** "PC yanıt veriyor" diyor.

## Akış

- [ ] Genel Bakış: durum, gecikme, indirme/yükleme, çıkış IP, grafik akıyor.
- [ ] Bağlan → durum BAĞLI; PC'de tünel açıldı.
- [ ] Bağlantıyı Kes → durum KAPALI; PC'de tünel kapandı.
- [ ] Onar ve Yeniden düğmeleri çalışıyor; hata mesajı yok.
- [ ] Kapsam: Discord/Brave anahtarları PC'deki kapsamı değiştiriyor (PC arayüzünde doğrula).
- [ ] Kapsam: "Tüm uygulamalar" anahtarı çalışıyor.
- [ ] Mod: Otomatik/WARP/DPI seçimi PC'de modu değiştiriyor.
- [ ] Profiller: aktif profil değişiyor; yeni profil kaydediliyor; profil siliniyor.
- [ ] Günlük: dört sekme, arama, kopyala, otomatik yenileme.
- [ ] Ayarlar: dil TR/EN anında değişiyor; yenileme aralığı 1/2/5/10 sn.
- [ ] Demo modu aç/kapa; PC olmadan arayüz çalışıyor.
- [ ] Uygulamayı arka plana at, geri dön: durum güncel.
- [ ] Ekranı döndür: sayfa ve ayarlar korunuyor.
- [ ] Uçak modu / Wi-Fi kapat: "PC'ye ulaşılamıyor" banner'ı çıkıyor, uygulama çökmüyor.
- [ ] Yanlış jeton: "Jeton geçersiz" uyarısı; doğru jetonla düzeliyor.
- [ ] PC'de motoru durdur/başlat: jeton değişir; telefonda yeni jeton girilince düzeliyor.
- [ ] Düşük pil / güç tasarrufu: arka planda poll duruyor, pil tüketimi makul.
- [ ] 24 saat açık bırakma: bellek artışı yok, ANR yok.

## Cihaz matrisi (doldurulacak)

| Cihaz | Üretici/ROM | Android | Ekran | Sonuç | Not |
|---|---|---|---:|---|---|
|  |  |  |  |  |  |
|  |  |  |  |  |  |

## Bilinen sınırlar

- Telefonun kendi trafiği tünellenmez; bu sürüm PC'deki tüneli yönetir.
- LAN modu düz HTTP + jetondur; genel Wi-Fi'da LAN erişimini kapatın.
- Özel uygulama ekleme PC arayüzünden yapılır.
- Yayın imzası henüz yok; APK debug anahtarıyla imzalıdır.
