# SetupPack ilerleme
Plan: C:\Users\krmkr\.claude\plans\prompt-md-dosyas-n-oku-profesyonel-inherited-dragon.md
## Limit kuralÄ± (usage-guard)
Her faz baÅŸÄ±nda + uzun adÄ±m Ã¶ncesi/sonrasÄ±: `powershell -NoProfile -File .claude/skills/usage-guard/scripts/cli-usage.ps1` (USAGE_GUARD_DIR=F:\kurulum\SetupPack\.claude)
OKâ†’devam (%90+ kÃ¼Ã§Ã¼k adÄ±m) | STOPâ†’adÄ±mÄ± bitir, commit, bu dosyayÄ± gÃ¼ncelle, arka planda `sleep <sn>; echo "KaldÄ±ÄŸÄ±n yerden profesyonel bir ÅŸekilde devam et"` | UNKNOWNâ†’bildir.
## Durum
- [x] Faz 0: usage-guard kuruldu (5%)
- [x] Faz 1 iskelet
- [x] Faz 2 core+detection+backup (21 test)
- [x] Faz 3 installer (38 test, gerçek 7-Zip kur/kaldır OK)
- [ ] Faz 4 tweak motoru


## Ertelenen (yönetici gerekli, kullanıcı dönünce tek UAC): gerçek tweak apply/revert diff, restore point, setup kur/kaldır testi. Kullanıcı dışarıda — UAC açma!

- Proje adı SetupPack olarak değiştirildi (kullanıcı isteği). Eski F:\kurulum\XNPForge klasörü VS Code kilidi yüzünden kaldı, sonda silinecek. GitHub repo: X1NPAR1/SetupPack.
