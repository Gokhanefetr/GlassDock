# GlassDock

Windows 11 için sıfırdan C# / WPF ile geliştirilmiş, hafif ve tamamen yerli **Apple macOS** deneyimi.

## Özellikler
* **Komple Şeffaf / Liquid Glass Apple Dock:** 60 FPS dalga büyütme animasyonu, yüksek çözünürlüklü uygulama ikonları, açık uygulama göstergeleri, çoklu pencere seçici, sürükle-bırak sabitleme ve sıralama.
* **4 Canlı Tema:** Komple Şeffaf (Kutusuz), Koyu Liquid Glass, Açık Buzlu Cam (macOS Light), Neon Parlak Kenar.
* **Dynamic Island:** Ekranın üst ortasında canlı müzik (Spotify/YouTube/Chrome şarkı adı, albüm kapağı ve animasyonlu ekolayzer), ses animasyonu, USB/disk ve şarj/pil bildirimleri.
* **macOS Kontrol Merkezi:** Canlı sistem ses slider'ı, medya kontrolleri, Wi-Fi / Bluetooth / Gece Işığı / Ekran Alıntısı, canlı CPU & RAM göstergeleri.
* **Süper Spotlight / Launchpad (`Alt + Space`):** Anlık uygulama arama, klasör/komut kısayolları, canlı hesap makinesi ve Google araması.
* **Stage Manager:** Ekranın solunda açık uygulamalar için yüzen cam kartlar.
* **Dinamik Duvar Kağıdı:** Günün saatine göre otomatik değişen (Sabah, Gündüz, Gün Batımı, Gece Aurora) 1920×1080 macOS tarzı duvar kağıtları.
* **macOS İmleç Stili:** Siyah-beyaz Apple ok, el ve metin imleç paketi.
* **StandBy / Fliqlo Saat Ekranı (`Alt + S`):** Tam ekran OLED büyük saat ekran koruyucusu (5 dk boşta otomatik devreye girer).
* **Temiz Apple Masaüstü (`Alt + H`):** Masaüstü ikonlarını silmeden tek kısayolla gizle / göster.
* **Akıllı Pencere Gizleme:** Büyük/tam ekran pencerelerde Dock otomatik gizlenir; fare en alt kenarda 0,3 sn bekleyince yumuşakça geri çıkar.

## Çalıştırma
Ek kurulum veya harici paket gerektirmez — Windows 11'in yerleşik PowerShell + .NET WPF altyapısıyla çalışır:

```powershell
powershell -STA -ExecutionPolicy Bypass -File .\GlassDock.ps1
```

## Kısayollar
| Kısayol | İşlev |
| :--- | :--- |
| `Alt + Space` | Süper Spotlight / Launchpad |
| `Alt + H` | Masaüstü ikonlarını gizle / göster |
| `Alt + S` | StandBy / Fliqlo saat ekranını aç |
