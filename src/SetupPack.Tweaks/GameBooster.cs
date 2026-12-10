using System.Diagnostics;
using SetupPack.Core.Abstractions;

namespace SetupPack.Tweaks;

public sealed record BoostCandidate(string ProcessName, string Title, long MemoryBytes, int Count, string? Path);

public sealed record BoostReport(int Closed, int Failed, long FreedBytes, string PreviousPlan);

/// <summary>
/// Game Booster: closes the background programs the user picked and switches to the High Performance
/// plan; <see cref="EndAsync"/> restores the previous plan. Processes are asked to close first
/// (CloseMainWindow), then ended. System processes are never offered.
/// </summary>
public sealed class GameBooster(IProcessRunner runner)
{
    /// <summary>Never offered or closed.</summary>
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "dwm", "csrss", "wininit", "winlogon", "lsass", "services", "smss", "svchost", "System", "Idle", "Registry",
        "SetupPack", "fontdrvhost", "sihost", "ctfmon", "RuntimeBroker", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost",
        "TextInputHost", "audiodg", "spoolsv", "MsMpEng", "SecurityHealthService", "SecurityHealthSystray", "conhost", "dllhost",
        "taskhostw", "WmiPrvSE", "LockApp", "ApplicationFrameHost", "SystemSettings", "powershell", "pwsh", "cmd", "WindowsTerminal",
        "Code", "devenv", "claude", "node", "dotnet", "steam", "EpicGamesLauncher", "Discord", "obs64", "nvcontainer", "NVDisplay.Container",
        "RadeonSoftware", "AMDRSServ", "amdow", "atieclxx", "atiesrxx",

        // game launchers' helpers and anti-cheat: closing them breaks games or triggers bans
        "steamwebhelper", "steamservice", "EpicWebHelper", "EpicOnlineServices", "EOSOverlayRenderer", "RiotClientServices", "RiotClientUx",
        "RiotClientCrashHandler", "vgc", "vgtray", "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "BEService_x64", "FACEIT", "faceitclient",
        "FACEITService", "Battle.net", "Agent", "EADesktop", "EABackgroundService", "UbisoftConnect", "upc", "GalaxyClient", "GalaxyClientService",
    };

    public static bool IsProtected(string processName) => Protected.Contains(processName);

    /// <summary>User programs with a window or high memory, grouped by name, heaviest first.</summary>
    public static List<BoostCandidate> Candidates(int top = 15)
    {
        var groups = new Dictionary<string, (string Title, long Mem, int Count, string? Path)>(StringComparer.OrdinalIgnoreCase);
        var session = Process.GetCurrentProcess().SessionId;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.SessionId != session || IsProtected(p.ProcessName))
                    {
                        continue;
                    }

                    var mem = p.WorkingSet64;
                    var title = p.MainWindowTitle;
                    if (title.Length == 0 && mem < 150L * 1024 * 1024)
                    {
                        continue;
                    }

                    groups.TryGetValue(p.ProcessName, out var g);
                    string? path = null;
                    try
                    {
                        path = g.Path ?? p.MainModule?.FileName;
                    }
                    catch (System.ComponentModel.Win32Exception)
                    {
                    }

                    groups[p.ProcessName] = (g.Title is { Length: > 0 } ? g.Title : title, g.Mem + mem, g.Count + 1, path);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                }
            }
        }

        return groups.Select(kv => new BoostCandidate(kv.Key, kv.Value.Title, kv.Value.Mem, kv.Value.Count, kv.Value.Path))
            .OrderByDescending(c => c.MemoryBytes).Take(top).ToList();
    }

    public async Task<BoostReport> StartAsync(IEnumerable<string> processNames, bool highPerformancePlan, CancellationToken ct = default)
    {
        var previous = PowerPlanHandler.ParseGuid((await runner.RunAsync("powercfg", "/getactivescheme", null, ct).ConfigureAwait(false)).StdOut);
        int closed = 0, failed = 0;
        long freed = 0;
        foreach (var name in processNames.Where(n => !IsProtected(n)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                using (p)
                {
                    try
                    {
                        var mem = p.WorkingSet64;
                        if (p.MainWindowHandle != IntPtr.Zero)
                        {
                            p.CloseMainWindow();
                        }

                        if (!p.WaitForExit(3000))
                        {
                            p.Kill(entireProcessTree: true);
                            p.WaitForExit(3000);
                        }

                        closed++;
                        freed += mem;
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        failed++;
                    }
                }
            }
        }

        if (highPerformancePlan)
        {
            await runner.RunAsync("powercfg", $"/setactive {PowerPlanHandler.High}", null, ct).ConfigureAwait(false);
        }

        return new BoostReport(closed, failed, freed, previous);
    }

    /// <summary>Restores the power plan that was active before boosting.</summary>
    public async Task EndAsync(string previousPlan, CancellationToken ct = default)
    {
        if (previousPlan.Length > 0)
        {
            await runner.RunAsync("powercfg", $"/setactive {previousPlan}", null, ct).ConfigureAwait(false);
        }
    }
}
