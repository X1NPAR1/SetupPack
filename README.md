<p align="center">
  <img src="assets/icon.png" width="96" alt="SetupPack logo">
</p>

<h1 align="center">SetupPack</h1>

<p align="center">
  <b>Kur · Hazırla · Hızlandır</b><br>
  Yeni ya da format atılmış bir Windows bilgisayarı tek tıkla hazır hale getiren, açık kaynak kurulum ve optimizasyon aracı.
</p>

<p align="center">
  🇹🇷 Türkçe · <a href="README.en.md">🇬🇧 English</a>
</p>

<p align="center">
  <img alt="Windows 10/11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?logo=windows">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet">
  <img alt="Lisans MIT" src="https://img.shields.io/badge/lisans-MIT-green">
  <img alt="Testler" src="https://img.shields.io/badge/test-68%20geçti-brightgreen">
</p>

---

SetupPack, DriverPack tarzı bir "her şeyi tek seferde kur" aracı. Ondan farkı daha kapsamlı olması ve **her yaptığı değişikliği geri alabilmesi**. Eksik runtime'ları bulup kurar, oyun platformlarını ve günlük programları yükler, Windows'un gereksiz özelliklerini kapatır, işlemci, ekran kartı ve ağ ayarlarını optimize eder. Oyun oynarken FPS'inizi arka planda izler ve FPS'i neyin düşürdüğünü kanıtıyla gösterir.

![Gösterge paneli](docs/screenshots/tr-dashboard.png)

## ✨ Özellikler

| | |
|---|---|
| 🔍 **Sistem tespiti** | Windows 10/11 sürümü ve edisyonu (Home/Pro/LTSC…), build, işlemci, ekran kartı ve sürücü yaşı, RAM (**XMP kapalı mı?**), diskler ve sağlık durumu, monitörler (**doğru Hz seçili mi?**) |
| 🧩 **Eksik bileşenler** | Visual C++ 2005–2022 (x86/x64), .NET Desktop Runtime 8/10, DirectX, XNA, OpenAL, Java 8/17/21 otomatik bulunur ve kurulur |
| 📦 **59 uygulama, 6 hazır paket** | Steam, Epic, EA, Ubisoft, Battle.net, GOG, Discord, tarayıcılar, OBS, 7-Zip, VS Code… Paketler: Oyuncu, Minecraft, Yayıncı, Ofis, Geliştirici, Minimal |
| 📊 **Alt ilerleme çubuğu** | Pencerenin en altında soldan sağa dolan çubuk: **%**, indirilen/toplam MB, **hız (MB/s)**, **tahmini kalan süre**, adım ve kurulan öğe |
| 🚀 **CPU hızlandırma** | Nihai/Yüksek Performans güç planı, çekirdek park etme kapalı, minimum işlemci durumu, ön plan önceliği, MMCSS oyun önceliği |
| 🎮 **GPU hızlandırma** | HAGS, pencereli oyun optimizasyonu, Oyun Modu, Game DVR kapalı, PCIe güç yönetimi kapalı |
| 🌐 **Ağ hızlandırma** | Hızlı DNS (Cloudflare), ağ kartı güç tasarrufu kapalı, Delivery Optimization P2P kapalı, NetworkThrottlingIndex |
| 🧹 **Windows'un gereksizleri** | Telemetri en aza, reklam kimliği, öneriler ve sponsorlu uygulamalar, Bing araması, Widget'lar, Copilot, arka plan uygulamaları ve gereksiz servisler kapatılır |
| 📈 **FPS izleme** | PresentMon (Intel, ETW) ile çalışır: **oyuna enjeksiyon yok, anti-cheat güvenli**. Ortalama FPS, %1 / %0.1 low ve takılma sayısını gösterir. CPU/GPU darboğazı, termal kısıtlama, VRAM, arka plan süreci, disk ve Hz sorunlarını tespit eder |
| 🛟 **Güvenlik ağı** | Her işlemden önce sistem geri yükleme noktası ve `.reg` yedeği alınır, her değişiklik SQLite günlüğüne yazılır. **Tek tıkla tümünü geri alabilirsiniz** |
| 🧾 **Sonuç raporu** | Kurulan her şey, değişen her ayar (önce → sonra), atlananlar, hatalar ve yedekler. HTML olarak da kaydedilir |
| 🌍 **Türkçe / İngilizce** | Arayüz iki dilli |

## 📸 Ekran görüntüleri

| Eksikler kuruluyor (alt ilerleme çubuğu) | Optimizasyon profilleri ve önizleme |
|---|---|
| ![İlerleme](docs/screenshots/tr-progress.png) | ![Optimizasyon](docs/screenshots/tr-optimize.png) |

| Sonuç raporu | Performans ve FPS analizi |
|---|---|
| ![Sonuç](docs/screenshots/tr-results.png) | ![Performans](docs/screenshots/tr-performance.png) |

| Sistem bilgisi | Eksikler ve uygulamalar |
|---|---|
| ![Sistem](docs/screenshots/tr-system.png) | ![Uygulamalar](docs/screenshots/tr-apps.png) |

| Yedekler ve geri al | Ayarlar |
|---|---|
| ![Yedekler](docs/screenshots/tr-backup.png) | ![Ayarlar](docs/screenshots/tr-settings.png) |

> Performans ekranındaki "Demo Game" oturumu, ekran görüntüsü için üretilmiş örnek veridir. İlerleme ekranı ise simüle edilmiş bir kurulumla çekilmiştir; gerçek kullanımda değerler winget indirmesinden gelir.

## 📥 Kurulum

1. [Releases](https://github.com/X1NPAR1/SetupPack/releases/latest) sayfasından **`SetupPack-Setup-x.y.z.exe`** dosyasını indirin.
2. Kurulumu çalıştırın. Program yalnızca kurulum ile çalışır, taşınabilir (portable) sürüm yoktur.
3. SetupPack'i başlatın. Sistem değişiklikleri için yönetici izni (UAC) ister.

> Kurulum dosyası henüz kod imzalı olmadığı için Windows SmartScreen uyarı gösterebilir: **Ek bilgi → Yine de çalıştır**.

**Gereksinimler:** Windows 10 1809+ veya Windows 11 (x64) ve winget (App Installer). .NET kurulumu gerekmez, uygulama kendi runtime'ı ile gelir.

## 🧭 Kullanım

1. **Gösterge Paneli → Tek Tıkla Hazırla:** bir profil seçin (Maksimum Performans / Dengeli / Kalite / Dizüstü) ve başlatın.
2. SetupPack sırasıyla **geri yükleme noktası → registry yedeği → eksik runtime ve uygulama kurulumu → optimizasyonlar → rapor** adımlarını yürütür.
3. **Sonuç Raporu** ekranında neyin kurulduğunu, hangi ayarın neyken neye değiştiğini, nelerin atlandığını görürsünüz.
4. Beğenmediğiniz bir şey olursa **Yedekler → Tümünü Geri Al** her şeyi eski haline döndürür.

## 🛡️ İlkeler

- **Windows Update ve Defender asla kapatılmaz.** Güncellemeler yalnızca oyun sırasında otomatik yeniden başlatma yapmayacak şekilde ayarlanır.
- **Lisans/aktivasyon atlatma, crack veya KMS yok.**
- Güvenliği düşüren ayarlar (VBS/HVCI, MPO) sadece **Uzman modunda**, kırmızı uyarıyla sunulur ve varsayılan olarak kapalıdır.
- "Sihirli FPS artışı" gibi kanıtsız iddialar yok. Her ayarın ne yaptığı ve risk seviyesi yazılıdır ([docs/TWEAKS.md](docs/TWEAKS.md)).
- **Hiçbir veri internete gönderilmez.**

## 🏗️ Mimari

```
src/
  SetupPack.Core         modeller, soyutlamalar (IRegistry, IServiceController, IProcessRunner)
  SetupPack.Detection    işletim sistemi ve donanım tespiti, sağlık uyarıları
  SetupPack.Backup       geri yükleme noktası, SQLite değişiklik günlüğü, .reg / sürücü / uygulama listesi yedeği
  SetupPack.Installer    winget, bağımlılık sıralama, ilerleme / hız / kalan süre
  SetupPack.Tweaks       uygula → doğrula → geri al motoru
  SetupPack.Performance  PresentMon, FPS istatistikleri, darboğaz analizi
  SetupPack.Reporting    HTML rapor
  SetupPack.App          WPF arayüz (MVVM)
catalog/                 apps.json (59 uygulama), tweaks.json (38 ayar)
installer/               Inno Setup betiği
```

Ayrıntılar: [ARCHITECTURE](docs/ARCHITECTURE.md) · [ADR](docs/ADR) · [TWEAKS](docs/TWEAKS.md) · [APPS](docs/APPS.md) · [SECURITY](docs/SECURITY.md) · [TEST_REPORT](docs/TEST_REPORT.md)

## 🔨 Kaynaktan derleme

```powershell
git clone https://github.com/X1NPAR1/SetupPack
cd SetupPack
dotnet test                 # 68 test
./build.ps1                 # artifacts\SetupPack-Setup-1.0.0.exe
```

Gereksinim: .NET 8 SDK (veya daha yenisi) ve Inno Setup 6 (`winget install JRSoftware.InnoSetup`).

## 🤝 Katkı

Yeni bir uygulama ya da ayar eklemek için kod yazmanıza gerek yok: `catalog/apps.json` veya `catalog/tweaks.json` dosyasına bir giriş ekleyip pull request açmanız yeterli. Her ayar için açıklama, risk seviyesi ve kaynak eklemeyi unutmayın.

## 📄 Lisans

[MIT](LICENSE) © X1NPAR1. PresentMon © Intel (MIT), winget © Microsoft.
