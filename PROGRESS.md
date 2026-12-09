# SetupPack ilerleme
Plan: C:\Users\krmkr\.claude\plans\prompt-md-dosyas-n-oku-profesyonel-inherited-dragon.md
## Limit kuralÃ„Â± (usage-guard)
Her faz baÃ…Å¸Ã„Â±nda + uzun adÃ„Â±m ÃƒÂ¶ncesi/sonrasÃ„Â±: `powershell -NoProfile -File .claude/skills/usage-guard/scripts/cli-usage.ps1` (USAGE_GUARD_DIR=F:\kurulum\SetupPack\.claude)
OKÃ¢â€ â€™devam (%90+ kÃƒÂ¼ÃƒÂ§ÃƒÂ¼k adÃ„Â±m) | STOPÃ¢â€ â€™adÃ„Â±mÃ„Â± bitir, commit, bu dosyayÃ„Â± gÃƒÂ¼ncelle, arka planda `sleep <sn>; echo "KaldÃ„Â±Ã„Å¸Ã„Â±n yerden profesyonel bir Ã…Å¸ekilde devam et"` | UNKNOWNÃ¢â€ â€™bildir.
## Durum
- [x] Faz 0: usage-guard kuruldu (5%)
- [x] Faz 1 iskelet
- [x] Faz 2 core+detection+backup (21 test)
- [x] Faz 3 installer (38 test, gerÃ§ek 7-Zip kur/kaldÄ±r OK)
- [x] Faz 4 tweak motoru (46 test; gerçek HKCU uygula/geri al diff=0)
- [x] Faz 5 performance+reporting (55 test)
- [ ] Faz 6 WPF UI + ekran görüntüleri


## Ertelenen (yÃ¶netici gerekli, kullanÄ±cÄ± dÃ¶nÃ¼nce tek UAC): gerÃ§ek tweak apply/revert diff, restore point, setup kur/kaldÄ±r testi. KullanÄ±cÄ± dÄ±ÅŸarÄ±da â€” UAC aÃ§ma!

- Proje adÄ± SetupPack olarak deÄŸiÅŸtirildi (kullanÄ±cÄ± isteÄŸi). Eski F:\kurulum\XNPForge klasÃ¶rÃ¼ VS Code kilidi yÃ¼zÃ¼nden kaldÄ±, sonda silinecek. GitHub repo: X1NPAR1/SetupPack.


