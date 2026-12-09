# ADR 0001 — WPF instead of WinUI 3
**Status:** Accepted
**Context:** WinUI 3 needs the Windows App SDK runtime, is harder to package with a classic setup and harder to screenshot/test headlessly.
**Decision:** WPF on .NET 8 with a custom Fluent-like dark/light theme (ResourceDictionary), MVVM via CommunityToolkit.Mvvm.
**Consequences:** Works on Windows 10 1809+ and 11 without extra runtimes; no native Mica (approximated with solid layered colors).
