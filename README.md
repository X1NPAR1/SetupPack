<p align="center">
  <img src="assets/logo-lockup.png" width="420" alt="SetupPack">
</p>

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
  <img alt="Testler" src="https://img.shields.io/badge/test-135%20geçti-brightgreen">
</p>

---

SetupPack, DriverPack tarzı bir "her şeyi tek seferde kur" aracı. Ondan farkı daha kapsamlı olması ve **her yaptığı değişikliği geri alabilmesi**. Eksik runtime'ları bulup kurar, oyun platformlarını ve günlük programları yükler, Windows'un gereksiz özelliklerini kapatır, işlemci, ekran kartı ve ağ ayarlarını optimize eder. Oyun oynarken FPS'inizi arka planda izler ve FPS'i neyin düşürdüğünü kanıtıyla gösterir.

![Gösterge paneli](docs/screenshots/tr-dashboard.png)

## ✨ Özellikler

| | |
|---|---|
| 🔍 **Sistem tespiti** | Windows 10/11 sürümü ve edisyonu (Home/Pro/LTSC…), build, işlemci, ekran kartı ve sürücü yaşı, RAM (**XMP kapalı mı?**), diskler ve sağlık durumu, monitörler (**doğru Hz seçili mi?**) |
| 🧩 **Eksik bileşenler** | Visual C++ 2005–2022 (x86/x64), .NET Desktop Runtime 8/10, DirectX, XNA, OpenAL, Java 8/17/21 otomatik bulunur ve kurulur |
| 📦 **68 uygulama, logolarıyla** | Steam, Epic Games, Riot (VALORANT), League of Legends, Discord, EA, Ubisoft, Battle.net, GOG, Xbox, Minecraft, Chrome, Firefox, **Brave, Opera GX**, Edge, Opera, Vivaldi, Tor, Spotify, OBS… Her bölümde **Tümünü seç / Temizle**. 6 hazır paket |
| 💾 **Depolama hesabı** | Seçilenlerin indirme boyutu, diskte kaplayacağı alan ve hedef diskteki boş alan. Yer yetmiyorsa uyarı verir |
| 📁 **Kurulum konumu** | Uygulamaları istediğiniz diske/klasöre kurun (ör. `D:\Oyunlar\Steam`). Runtime'lar ve Store uygulamaları sistem diskinde kalır |
| ⬇️ **İndirilenler sayfası** | Steam tarzı: şu an indirilen (büyük ilerleme + hız grafiği), sırada olanlar, tamamlananlar, başarısızlar. Alt çubuğun ortasındaki **İndirilenler** butonuyla her yerden açılır. Geçmiş varsayılan 3 gün tutulur |
| 🖥️ **Sürücüler** | Ekran kartı (NVIDIA / AMD / Intel) algılanır, **üreticinin resmi sürücü aracı otomatik seçilir**. Sürücüsü olmayan / hatalı aygıtlar listelenir, **Windows Update üzerinden Microsoft imzalı sürücüler** taranır ve kurulur |
| 🪄 **Windows'u yeniden kurdum** | Sıfır bilgisayar sihirbazı: temel bileşenler + ekran kartı sürücüsü + Windows Update sürücüleri + önerilen ayarlar otomatik seçilir, ardından "Bunları da kurabilirsiniz" adımında Steam, Discord, tarayıcılar vb. logolu kartlarla seçilir |
| 🎮 **Oyun / uygulama profilleri** | Açık uygulamalardan veya EXE seçerek program ekleyin; ona özel **yüksek performanslı GPU**, **tam ekran optimizasyonu kapalı**, **kalıcı yüksek CPU/G-Ç önceliği**, **ağ önceliği (QoS DSCP 46)**, Defender istisnası, yönetici olarak çalıştır, DPI ayarı. Hepsi geri alınabilir |
| ⏯️ **İndirme kontrolü** | Duraklat / devam et, tek tek veya tümünü iptal et, **Öne al**, **Hemen başlat**; gerçekçi ve yumuşatılmış kalan süre |
| 🔄 **Uygulama güncellemeleri ve kaldırma** | Kurulu programların yeni sürümleri (winget upgrade) listelenir ve tek tıkla güncellenir; kurulu uygulamalar kartından kaldırılır |
| 🚀 **Başlangıç uygulamaları** | Windows ile başlayan programları aç/kapat (Görev Yöneticisi ile aynı mekanizma, geri alınabilir) |
| 🛠️ **Tek tıkla düzelt** | Monitör düşük Hz'de kaldıysa en yüksek Hz'e al, Game DVR, disk temizliği gibi uyarıları tek tıkla düzelt |
| 📊 **Önce / sonra karşılaştırma** | İki FPS oturumunu karşılaştır: ortalama FPS, %1 / %0.1 low, kare süresi, takılma/dk (%) |
| 📦 **Profil taşıma (.sppack)** | Seçili uygulamalar, ayarlar, oyun profilleri ve kurulum konumu başka bilgisayara aktarılır |
| 🔄 **Otomatik güncelleme** | GitHub Releases'tan yeni sürüm denetlenir, SHA256 ile doğrulanır, onayla sessizce kurulur ve uygulama yeniden başlar |
| ⚡ **Anında açılış** | Son tarama önbellekten yüklenir, sistem arka planda taranır; tek örnek çalışır |
| 🧰 **Araçlar** | **Disk temizliği** (13 kategori, gerçek boyut), **DNS hız testi** (en hızlısını uygula), **ping / jitter / paket kaybı**, **internet hız testi**, **büyük dosyalar**, **pil sağlığı**, **haftalık otomatik bakım**, **HTML sistem raporu** |
| 🚀 **Oyun hızlandırıcı** | Seçtiğiniz arka plan programlarını kapatır, Yüksek Performans planına geçer; Bitir ile eski plan geri gelir |
| ⚙️ **Ayarlar** | Windows ile başlat, tepsiye küçült, bildirimler, varsayılan profil, kurulum konumu, başlamadan onay, açılışta sürücü tarama, geçmiş süresi, otomatik FPS izleme |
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

| Uygulamalar: popüler kartlar, tümünü seç, depolama ve kurulum konumu | İndirilenler (Steam tarzı): şu an, sırada, tamamlananlar |
|---|---|
| ![Uygulamalar](docs/screenshots/tr-apps.png) | ![İndirilenler](docs/screenshots/tr-progress.png) |

| Sürücüler: ekran kartına göre sürücü + Windows Update | Optimizasyon profilleri ve önizleme |
|---|---|
| ![Sürücüler](docs/screenshots/tr-drivers.png) | ![Optimizasyon](docs/screenshots/tr-optimize.png) |

| Sonuç raporu | Performans ve FPS analizi |
|---|---|
| ![Sonuç](docs/screenshots/tr-results.png) | ![Performans](docs/screenshots/tr-performance.png) |

| Windows'u yeniden kurdum sihirbazı | Oyun / uygulama profilleri |
|---|---|
| ![Sihirbaz](docs/screenshots/tr-wizard2.png) | ![Oyunlar](docs/screenshots/tr-games.png) |

| Araçlar | Sistem bilgisi |
|---|---|
| ![Araçlar](docs/screenshots/tr-tools.png) | ![Sistem](docs/screenshots/tr-system.png) |

| Ayarlar | Oyun hızlandırıcı ve profiller |
|---|---|
| ![Ayarlar](docs/screenshots/tr-settings.png) | ![Oyunlar](docs/screenshots/tr-games.png) |

> Performans ekranındaki "Demo Game" oturumu, ekran görüntüsü için üretilmiş örnek veridir. İlerleme ekranı ise simüle edilmiş bir kurulumla çekilmiştir; gerçek kullanımda değerler winget indirmesinden gelir.

## 📥 Kurulum

1. [Releases](https://github.com/X1NPAR1/SetupPack/releases/latest) sayfasından **`SetupPack-Setup-2.77.0.exe`** dosyasını indirin.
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
catalog/                 apps.json (68 uygulama), tweaks.json (38 ayar), icons.json + appicons/ (logolar)
installer/               Inno Setup betiği
```

Ayrıntılar: [ARCHITECTURE](docs/ARCHITECTURE.md) · [ADR](docs/ADR) · [TWEAKS](docs/TWEAKS.md) · [APPS](docs/APPS.md) · [SECURITY](docs/SECURITY.md) · [TEST_REPORT](docs/TEST_REPORT.md)

## 🔨 Kaynaktan derleme

```powershell
git clone https://github.com/X1NPAR1/SetupPack
cd SetupPack
dotnet test                 # 135 test
./build.ps1                 # artifacts\SetupPack-Setup-1.0.0.exe
```

Gereksinim: .NET 8 SDK (veya daha yenisi) ve Inno Setup 6 (`winget install JRSoftware.InnoSetup`).

## 🤝 Katkı

Yeni bir uygulama ya da ayar eklemek için kod yazmanıza gerek yok: `catalog/apps.json` veya `catalog/tweaks.json` dosyasına bir giriş ekleyip pull request açmanız yeterli. Her ayar için açıklama, risk seviyesi ve kaynak eklemeyi unutmayın.

## 📄 Lisans

[MIT](LICENSE) © X1NPAR1. Logo Figma'da tasarlandı. PresentMon © Intel (MIT), winget © Microsoft. Uygulama logoları [Simple Icons](https://simpleicons.org) (CC0) ve ilgili projelerin kendi ikonlarıdır; markalar sahiplerine aittir.
