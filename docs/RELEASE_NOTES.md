## SetupPack v2.74.0

**Yenilikler**
- ⚡ **Anında açılış:** son tarama önbellekten yüklenir, sistem arka planda yeniden taranır ("Son tarama" + Yeniden tara)
- ⏯️ **İndirme kontrolü:** duraklat / devam et, tek tek veya tümünü iptal et, **Öne al** (sıradakinden önce), **Hemen başlat** (mevcut indirmeyi duraklatıp önce bunu kurar)
- ⏱️ **Gerçekçi kalan süre:** başlangıçtan beri ortalama hıza göre hesaplanır, yumuşatılır; ilk saniyelerde "hesaplanıyor…", duraklatınca donar (artık 24 saat gibi uçuk değerler yok)
- 🔧 **Optimizasyon geri bildirimi:** Uygula'ya basınca canlı durum kartı (geri yükleme noktası, her ayar için ✓/✗); hatalar artık sessizce yutulmuyor
- 🔄 **Otomatik güncelleme:** GitHub Releases'tan yeni sürüm denetlenir, SHA256 ile doğrulanır, onayla sessizce kurulur ve uygulama yeniden başlar
- 🏷️ Sürümler artık GitHub Actions ile otomatik oluşturuluyor (setup + .sha256)

**What's new**
- Instant start from the last scan with background rescan · pause / resume / cancel / move-up / start-now in the download queue · realistic, smoothed ETA · live feedback when applying optimizations · SHA256-verified auto-update from GitHub Releases · automated releases.

**Kurulum / Install:** `SetupPack-Setup-2.74.0.exe` (imzasız / unsigned — SmartScreen: Ek bilgi → Yine de çalıştır / More info → Run anyway).
