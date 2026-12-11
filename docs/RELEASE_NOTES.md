## SetupPack v2.77.0

**Yeni: oyun odaklı özellikler, çökme geçmişi ve güvenilirlik**
1. 💥 **Çökmeler sayfası**: mavi ekranları (durdurma kodu, anlamı, olası neden) ve beklenmedik kapanmaları tarihleriyle listeler. **Genel kontrol** butonu disk sağlığını, dosya sistemini, DISM ve sfc durumunu, GPU sıcaklığını ve sürücü yaşını kontrol eder (yalnızca okur). Bellek testi kısayolu da bu sayfada.
2. 🌡️ **Canlı GPU sensörleri**: NVIDIA, AMD ve Intel kartlarda sıcaklık, kullanım, VRAM ve fan. Değerler FPS oturumlarına da kaydedilir.
3. 🖥️ **HDR anahtarı** (monitör başına) ve **VRR / pencereli oyun iyileştirmesi** (geri alınabilir).
4. 🎮 **Kurulu oyunları bulma**: Steam, Epic, GOG, Riot ve Battle.net kütüphaneleri taranır. Bulunan oyuna tek tıkla performans profili eklenir.
5. 🚀 **Oyun açılınca otomatik hızlandırma**: oyun algılanınca seçili programlar kapatılır, oyun bitince güç planı geri gelir.
6. 🧠 **Bekleme belleği temizleyici**: elle veya oyun sırasında boş RAM 1 GB'ın altına düştüğünde otomatik çalışır.
7. 📂 **Uygulama başına kurulum konumu**: indirme başlamadan her uygulamanın klasörü sorulur (ör. Discord C:, Steam D:) ve seçim hatırlanır.
8. 💾 **Kişisel dosya yedeği**: Masaüstü, Belgeler, Resimler ve oyun kayıtları kopyalanır. Yedekleme artımlıdır ve her dosya SHA-256 ile doğrulanır.
9. 🔧 **Sürücü yedekleri listesi** ve tek tıkla geri yükleme.
10. ⏰ **Windows Update etkin saatleri** ve ☕ **JAVA_HOME seçimi**. İkisi de geri alınabilir.
11. 🧭 **Tepsi menüsü**: tüm sayfalara, GitHub deposuna ve kapatma seçeneğine sağ tıkla ulaşılır.
12. 🛡️ **Güvenilirlik**: arka planda oluşan hatalar günlüğe yazılıyor ve İngilizce arayüz tutarlı hale getirildi. Dil anahtarları her derlemede otomatik denetleniyor.

**New:** crash history page (blue screens explained + unexpected shutdowns) with a read-only general check, live GPU temperature/load/VRAM/fan for every vendor, per-monitor HDR switch and VRR, installed game detection (Steam/Epic/GOG/Riot/Battle.net), auto boost when a game starts, standby memory cleaner, per-app install locations, personal file backup, driver backup restore, Windows Update active hours, JAVA_HOME picker, full tray menu, reliability fixes.

Bu sürüm yayınlanmadan önce temiz bir Windows sanal makinesinde yönetici olarak uçtan uca test edildi. 2.76.0 kullananlara güncelleme otomatik olarak teklif edilir.
