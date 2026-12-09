## SetupPack v2.75.0

**Yenilikler**
- 🔄 **Uygulama güncellemeleri:** kurulu programların yeni sürümleri (winget upgrade) listelenir, seçilenler tek tıkla güncellenir — İndirilenler sayfasında duraklat / iptal / öne al ile
- 🗑️ **Kaldır:** kurulu uygulamalar kartlarından kaldırılabilir
- 🚀 **Başlangıç uygulamaları:** Windows ile başlayan programları aç/kapat (Görev Yöneticisi ile aynı mekanizma, geri alınabilir)
- 🖥️ **Ekran Hz "Düzelt":** monitör düşük Hz'de kaldıysa uyarıdaki **Düzelt** butonu en yüksek Hz'i seçer (geri alınabilir); diğer uyarılarda da tek tık düzeltme
- 📊 **Önce / sonra FPS karşılaştırması:** iki oyun oturumunu seç, ortalama FPS, %1 / %0.1 low, kare süresi ve takılma farkını yüzde olarak gör
- 📦 **Profil dışa / içe aktar (.sppack):** seçili uygulamalar, ayarlar, oyun profilleri ve kurulum konumu başka bilgisayara taşınır
- 🧱 **Tek örnek:** program ikinci kez açılınca açık pencere öne gelir (tekrar UAC sormaz)
- 📝 **Günlük (log) ve hata yakalama:** beklenmeyen hatalar gösterilir ve kaydedilir; Ayarlar'dan klasör açılır
- 🧹 FPS oturumları için saklama süresi (varsayılan 30 gün)
- ✅ Bu sürüm, yayınlanmadan önce **temiz bir Windows sanal makinesinde yönetici olarak** uçtan uca test edildi: tüm sistem ayarları uygulandı → doğrulandı → geri alındı (fark yok), winget kurulum/kaldırma, önceki sürümden **sessiz otomatik güncelleme** ve kalıntısız kaldırma.

**What's new**
- App updates (winget upgrade) and uninstall through the download queue · startup apps manager · one-click "Fix" for low refresh rate and other warnings · before/after FPS comparison · .sppack profile export/import · single instance · logging and crash handling · FPS session retention · releases are now gated by an admin end-to-end test on a clean Windows VM.

**Kurulum / Install:** `SetupPack-Setup-2.75.0.exe` — SetupPack 2.74.0 kullanıyorsanız güncelleme otomatik olarak teklif edilir. / If you run 2.74.0, the update is offered automatically.
