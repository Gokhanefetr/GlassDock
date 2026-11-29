# GlassDock

Windows 11 için sıfırdan C# / WPF ile geliştirilmiş, hafif ve tamamen yerli **Liquid Glass Dock & Tema** deneyimi.

## Özellikler
* **Sade Alt Dock (Üst Çubuksuz):** Üst çubuk ve Dynamic Island kaldırıldı — yalnızca akıcı 60 FPS dalga büyütme animasyonlu, gerçek UWP/Store ikon destekli, odaklanmış pencere göstergeli ve sürükle-bırak destekli alt Dock.
* **Tema & Duvar Kağıdı Galerisi:** Dock üzerindeki Ayarlar ikonundan veya sağ tık menüsünden açılan modern görsel ayar penceresi; `wallpapers/` klasöründeki yüksek çözünürlüklü (2K) doğa ve şehir fotoğraflarını önizleyip tek tıkla uygulayın ya da kendi fotoğraflarınızı klasöre ekleyin.
* **4 Canlı Dock Teması:** Koyu Liquid Glass, Açık Buzlu Cam, Minimal Şeffaf (Kutusuz), Aurora Neon.
* **Kontrol Merkezi:** Albüm kapaklı canlı medya kontrolleri, macOS tarzı ses sürgüsü, pil/CPU/RAM göstergeleri, tek tıkla duvar kağıdı değiştirme, Wi-Fi / Bluetooth / Ekran Alıntısı.
* **Spotlight / Başlat (`Alt + Space`):** Ok tuşlarıyla klavye gezinmesi, anlık uygulama arama, klasör/komut kısayolları, canlı hesap makinesi ve Google araması.
* **Dinamik Duvar Kağıdı:** Günün saatine göre (Sabah Yosemite, Gündüz Alpler, Gün Batımı Yayla, Gece Kuzey Işıkları) otomatik değişen gerçek 2K fotoğraflar.
* **İsteğe Bağlı Araçlar:** Stage Manager (sol pencere kartları), StandBy / Fliqlo tam ekran saat (`Alt + S`), masaüstü ikonlarını tek tuşla gizleme (`Alt + H`), isteğe bağlı macOS imleç paketi.

## Derleme ve Çalıştırma

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
powershell -STA -ExecutionPolicy Bypass -File .\GlassDock.ps1
```

## Kısayollar
| Kısayol | İşlev |
| :--- | :--- |
| `Alt + Space` | Spotlight / Başlat |
| `Alt + H` | Masaüstü ikonlarını gizle / göster |
| `Alt + S` | StandBy / Fliqlo saat ekranını aç |
