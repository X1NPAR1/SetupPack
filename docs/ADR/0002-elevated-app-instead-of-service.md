# ADR 0002 — Elevated app, no Windows Service in v1
**Status:** Accepted
**Context:** The spec proposes a separate LocalSystem agent + named-pipe IPC. That doubles the attack surface (IPC endpoint) and complicates install/uninstall.
**Decision:** v1 runs as a single elevated process (`requireAdministrator`). All privileged operations are behind interfaces (`IRegistry`, `IServiceController`, `IProcessRunner`) so they can move into an agent later without touching callers. No arbitrary-command endpoint exists.
**Consequences:** UAC prompt at start; background FPS monitoring runs only while the app (tray) is running.
