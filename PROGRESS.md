# XNPForge ilerleme
Plan: C:\Users\krmkr\.claude\plans\prompt-md-dosyas-n-oku-profesyonel-inherited-dragon.md
## Limit kuralı (usage-guard)
Her faz başında + uzun adım öncesi/sonrası: `powershell -NoProfile -File .claude/skills/usage-guard/scripts/cli-usage.ps1` (USAGE_GUARD_DIR=F:\kurulum\XNPForge\.claude)
OK→devam (%90+ küçük adım) | STOP→adımı bitir, commit, bu dosyayı güncelle, arka planda `sleep <sn>; echo "Kaldığın yerden profesyonel bir şekilde devam et"` | UNKNOWN→bildir.
## Durum
- [x] Faz 0: usage-guard kuruldu (5%)
- [x] Faz 1 iskelet
- [x] Faz 2 core+detection+backup (21 test)
- [ ] Faz 3 installer
