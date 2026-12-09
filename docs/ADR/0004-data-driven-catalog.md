# ADR 0004 — JSON catalogs for apps and tweaks
**Status:** Accepted
**Decision:** Apps (`catalog/apps.json`) and tweaks (`catalog/tweaks.json`) are data. Tweak types: `registry`, `service`, `powercfg`, `command` (with explicit apply/revert commands). Each tweak stores its previous state in SQLite before change.
**Consequences:** New items need no code change; every type has generic Apply/Verify/Revert that is unit tested once.
