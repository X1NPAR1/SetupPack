# SetupPack — TODO / kaldığım yer

Son güncelleme: 2026-12-10 04:56. Kullanıcı kuralı: iş bitince veya limit %95'te / 05:30'da `shutdown -s -f -t 10`.
Kullanıcıyla her zaman Türkçe konuş. Her zaman `-c Release` ile derle/test et (VS Code Debug obj'yi siliyor).

## ✅ Çözüldü (05:01): gh tarayıcı ile giriş yapıldı, main + v2.76.0 etiketi push edildi, CI GitHub'da çalışıyor.
## (eski) ENGEL (04:57)
- GitHub CLI token geçersiz: önce kullanıcı `gh auth login -h github.com` yapmalı.
- Sonra: `git push origin main` ve `git push origin v2.76.0` (etiket yerelde hazır) → CI yayınlar.

## v2.76.0 (bu oturum)
- [x] Araçlar sayfası: disk temizliği, DNS hız testi (+en hızlıyı uygula), ping/jitter/kayıp, hız testi, büyük dosyalar, pil sağlığı, haftalık bakım (--maintenance), sistem raporu
- [x] Oyun hızlandırıcı (anti-cheat ve launcher yardımcıları korumalı)
- [x] 135 test geçti, README/RELEASE_NOTES/ekran görüntüleri güncel, sürüm 2.76.0
- [ ] `git tag v2.76.0` → CI: build → e2e (temiz VM, yönetici) → release. Kontrol: `gh run list --repo X1NPAR1/SetupPack --workflow build.yml --limit 3`
- [ ] Release'te `SetupPack-Setup-2.76.0.exe` + `.sha256` var mı? `gh release view v2.76.0 --repo X1NPAR1/SetupPack`
- [ ] Güncelleme doğrulaması: `dotnet test tests\SetupPack.Tests -c Release --filter "FullyQualifiedName~Real_update"` (2.75 → 2.76 teklif + SHA256)
- [ ] e2e başarısız olursa: log → `gh run view <id> --log --job <e2e id>`; düzelt, `git tag -d v2.76.0; git push origin :refs/tags/v2.76.0`, tekrar etiketle

## Sonraki fikirler (öncelik sırasıyla)
1. e2e'ye --maintenance modu testi (temizlik log'u) ve DNS benchmark uygula/geri al testi
2. Bakım görevinin son çalışma zamanını Araçlar'da göster (schtasks /Query /V)
3. Temizlik için "son temizlik: X GB boşaltıldı" geçmişi
4. Oyun hızlandırıcı: oyun algılanınca otomatik başlat/bitir (GameMonitor ile)
5. Kod imzalama sertifikası (SmartScreen) — kullanıcıdan sertifika gerekiyor
