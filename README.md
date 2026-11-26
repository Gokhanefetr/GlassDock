<p align="center">
  <img src="https://capsule-render.vercel.app/api?type=waving&color=0:0d1117,50:0a84ff,100:bf5af2&height=180&section=header&text=GlassDock&fontSize=54&fontColor=ffffff&fontAlignY=38&desc=Windows%2011%20i%C3%A7in%20Yerli%20Apple%20macOS%20Liquid%20Glass%20Masa%C3%BCst%C3%BC%20Paketi&descAlignY=64&descSize=15" alt="GlassDock Banner" />
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Platform-Windows%2011-0078D6?style=for-the-badge&logo=windows11&logoColor=white" alt="Windows 11" />
  <img src="https://img.shields.io/badge/Language-C%23%20%2F%20WPF-239120?style=for-the-badge&logo=csharp&logoColor=white" alt="C# WPF" />
  <img src="https://img.shields.io/badge/Dependencies-Zero-30D158?style=for-the-badge" alt="Zero Dependencies" />
  <img src="https://img.shields.io/badge/Style-macOS%20Liquid%20Glass-5E5CE6?style=for-the-badge&logo=apple&logoColor=white" alt="macOS Style" />
</p>

---

**GlassDock**, Windows 11 için harici hiçbir ağır kurulum veya üçüncü parti kütüphane gerektirmeden sıfırdan **C# / WPF + Win32 + WinRT** ile geliştirilmiş hafif ve modern **Apple macOS** masaüstü paketidir.

## Özellikler
* **Komple Şeffaf / Liquid Glass Apple Dock:** 60 FPS dalga büyütme animasyonu, yüksek çözünürlüklü uygulama ikonları, açık uygulama göstergeleri, çoklu pencere seçici, sürükle-bırak sabitleme ve sıralama.
* **4 Canlı Tema:** *Komple Şeffaf (Kutusuz)*, *Koyu Liquid Glass*, *Açık Buzlu Cam (macOS Light)* ve *Neon Parlak Kenar*.
* **Dynamic Island:** Ekranın üst ortasında canlı müzik (*Spotify / YouTube / Chrome / Brave* şarkı adı, gerçek albüm kapağı ve animasyonlu ekolayzer), canlı ses barı, USB/harici disk ve şarj/pil bildirimleri.
* **macOS Kontrol Merkezi:** Canlı sistem ses slider'ı, medya kontrolleri, Wi-Fi / Bluetooth / Gece Işığı / Ekran Alıntısı, canlı CPU & RAM göstergeleri.
* **Süper Spotlight / Launchpad (`Alt + Space`):** Anlık uygulama arama, klasör/komut kısayolları, canlı hesap makinesi ve Google araması.
* **Stage Manager:** Ekranın solunda GPU hızlandırmalı akıcı cam uygulama kartları.
* **Dinamik Duvar Kağıdı:** Günün saatine göre otomatik değişen (*Sabah, Gündüz, Gün Batımı, Gece Aurora*) 1920×1080 macOS tarzı duvar kağıtları.
* **macOS İmleç Stili:** Keskin siyah-beyaz Apple ok, el ve metin imleç paketi.
* **StandBy / Fliqlo Saat Ekranı (`Alt + S`):** Tam ekran OLED büyük saat ekran koruyucusu (5 dk boşta otomatik devreye girer).
* **Temiz Apple Masaüstü (`Alt + H`):** Masaüstü ikonlarını silmeden tek kısayolla gizle / göster.
* **Akıllı Pencere Gizleme:** Büyük/tam ekran pencerelerde Dock otomatik gizlenir; fare en alt kenarda 0,3 sn bekleyince yumuşakça geri çıkar.

## Kurulum & Çalıştırma
Ek paket veya derleyici kurulumu gerekmez — Windows 11'in yerleşik PowerShell + .NET WPF altyapısıyla doğrudan çalışır:

```powershell
git clone https://github.com/Gokhanefetr/GlassDock.git
cd GlassDock
powershell -STA -ExecutionPolicy Bypass -File .\GlassDock.ps1
```

## Kısayollar
| Kısayol | İşlev |
| :--- | :--- |
| `Alt + Space` | Süper Spotlight / Launchpad |
| `Alt + H` | Masaüstü ikonlarını gizle / göster |
| `Alt + S` | StandBy / Fliqlo saat ekranını aç |
