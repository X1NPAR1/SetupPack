# ADR 0003 — Inno Setup installer (setup required)
**Status:** Accepted
**Decision:** Ship only `SetupPack-Setup.exe` built with Inno Setup 6 (self-contained .NET publish, Program Files, Start menu, uninstaller that removes program files). No portable zip. The app checks it runs from an installed location (registry key written by setup) and refuses to run otherwise.
**Consequences:** Unsigned builds trigger SmartScreen until a code-signing certificate is available (documented in SECURITY.md).
