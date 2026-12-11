# SetupPack — TODO / kaldığım yer

Kullanıcıyla her zaman Türkçe konuş. Her zaman `-c Release` ile derle/test et. Plan: ~/.claude/plans/prompt-md-dosyas-n-oku-profesyonel-inherited-dragon.md
v2.76.0 yayında (Latest). Hedef: v2.77.0 (her şey test edilmiş, tag → CI E2E → release).

## v2.77.0
- [x] A1 güvenilirlik (catch'ler, Fire yardımcısı, ScreenshotMode MessageBox)
- [x] A2 İngilizce tutarlılık (ternary/sabit metinler → Loc)
- [x] A3 kullanılmayan Loc anahtarları + risk rozetleri, Loc denetim testi
- [x] D14 oyun kütüphanesi tespiti (Steam/Epic/GOG/Riot/Battle.net)
- [x] D11 GPU sıcaklık/kullanım (nvidia-smi / sayaç)
- [x] L1 uygulama başına kurulum konumu: indirme başlarken her seferinde sor (Discord C:, Steam D: gibi), winget --location uygulama bazında, desteklemeyenleri belirt
- [x] C7 kişisel dosya yedekleme
- [x] C8 sürücü yedeği listesi + geri yükleme
- [x] C9 Windows Update etkin saatler
- [x] C10 JAVA_HOME seçimi
- [x] D12 HDR + VRR
- [x] D13 oyun açılınca otomatik hızlandırma
- [x] D15 standby RAM temizleyici
- [x] E16 Mavi ekran (BSOD) geçmişi sayfası: Minidump + Olay Günlüğü (BugCheck 1001, Kernel-Power 41), hata kodu + TR/EN açıklama + olası neden (sürücü adı), tarih listesi, "Genel kontrol" butonu (sfc/DISM/chkdsk taraması, sürücü yaşı, RAM teşhisi önerisi)
- [x] T1 tepsi menüsü (sayfalar, GitHub, kapat)
- [ ] B4 koyu tema (ertelendi: XAML fırçaları donmuş; StaticResource→DynamicResource gerekli) — v2.78
- [ ] B5 erişilebilirlik
- [ ] B6 sihirbaz 5 adım
- [ ] doküman/ekran görüntüleri, sürüm 2.77.0, tag, CI, Real_update doğrulama