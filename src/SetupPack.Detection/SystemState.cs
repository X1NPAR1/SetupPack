using System.Text.RegularExpressions;
using SetupPack.Core.Abstractions;
using SetupPack.Core.Platform;

namespace SetupPack.Detection;

public sealed record SystemState(
    string ActivePowerPlan,
    bool GameMode,
    bool Hags,
    bool VbsRunning,
    bool GameDvr,
    bool DefenderRealtime,
    int StartupItems);

public enum HealthSeverity
{
    Info,
    Warning,
    Critical,
}

public sealed record HealthWarning(HealthSeverity Severity, string Tr, string En, string? FixTweakId = null)
{
    public string Text => SetupPack.Core.Models.Localized.Language == "en" ? En : Tr;
}

public sealed record SystemReport(OsInfo Os, HardwareInfo Hardware, SystemState State, IReadOnlyList<HealthWarning> Warnings)
{
    /// <summary>0-100 score: starts at 100, minus 15 per critical and 7 per warning.</summary>
    public int HealthScore => Math.Clamp(100 - Warnings.Sum(w => w.Severity switch { HealthSeverity.Critical => 15, HealthSeverity.Warning => 7, _ => 0 }), 0, 100);
}

public static partial class SystemInspector
{
    public static SystemReport Inspect(IRegistry registry)
    {
        var os = OsInfo.Detect(registry);
        var hw = HardwareDetector.Detect();
        var state = ReadState(registry);
        return new SystemReport(os, hw, state, Evaluate(hw, state));
    }

    public static SystemState ReadState(IRegistry r)
    {
        static bool IsOne(RegistryValueSnapshot s) => s.Exists && s.Value is int i && i == 1;
        var plan = ProcessRunner.RunSync("powercfg", "/getactivescheme").StdOut;
        var m = PlanName().Match(plan);
        var gameMode = r.Read(@"HKCU\Software\Microsoft\GameBar", "AutoGameModeEnabled");
        var hags = r.Read(@"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");
        var dvr = r.Read(@"HKCU\System\GameConfigStore", "GameDVR_Enabled");
        var vbs = false;
        try
        {
            using var s = new System.Management.ManagementObjectSearcher(@"root\Microsoft\Windows\DeviceGuard", "SELECT VirtualizationBasedSecurityStatus FROM Win32_DeviceGuard");
            vbs = s.Get().Cast<System.Management.ManagementObject>().Any(o => Convert.ToInt32(o["VirtualizationBasedSecurityStatus"]) == 2);
        }
        catch (Exception ex) when (ex is System.Management.ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
        }

        var defenderOff = IsOne(r.Read(@"HKLM\SOFTWARE\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring"));
        var startup = CountValues(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run");
        return new SystemState(
            m.Success ? m.Groups[1].Value : plan.Trim(),
            !gameMode.Exists || IsOne(gameMode),
            hags.Exists && hags.Value is int h && h == 2,
            vbs,
            !dvr.Exists || IsOne(dvr),
            !defenderOff,
            startup);
    }

    public static List<HealthWarning> Evaluate(HardwareInfo hw, SystemState state)
    {
        var w = new List<HealthWarning>();
        if (hw.Ram.LikelyXmpOff)
        {
            w.Add(new(HealthSeverity.Warning,
                $"RAM {hw.Ram.ConfiguredSpeedMhz} MHz'de çalışıyor, nominal hızı {hw.Ram.RatedSpeedMhz} MHz. BIOS'tan XMP/EXPO'yu açın.",
                $"RAM runs at {hw.Ram.ConfiguredSpeedMhz} MHz but is rated {hw.Ram.RatedSpeedMhz} MHz. Enable XMP/EXPO in BIOS."));
        }

        foreach (var d in hw.Displays.Where(d => d.BelowMaxRefresh))
        {
            w.Add(new(HealthSeverity.Warning,
                $"{d.Name} {d.CurrentHz} Hz'de, desteklenen en yüksek {d.MaxHz} Hz.",
                $"{d.Name} runs at {d.CurrentHz} Hz, maximum supported is {d.MaxHz} Hz.", "display.maxrefresh"));
        }

        foreach (var g in hw.Gpus.Where(g => g.DriverAgeDays > 180 && g.Vendor != "Other"))
        {
            w.Add(new(HealthSeverity.Warning,
                $"{g.Name} sürücüsü {g.DriverAgeDays} günlük. Güncellemeniz önerilir.",
                $"{g.Name} driver is {g.DriverAgeDays} days old. Updating is recommended."));
        }

        foreach (var v in hw.Volumes.Where(v => v.FreePercent < 10))
        {
            w.Add(new(v.FreePercent < 5 ? HealthSeverity.Critical : HealthSeverity.Warning,
                $"{v.Letter} sürücüsünde boş alan %{v.FreePercent:0}.",
                $"{v.Letter} has only {v.FreePercent:0}% free space.", "storage.cleanup"));
        }

        foreach (var disk in hw.Disks.Where(d => d.Health is "Warning" or "Unhealthy"))
        {
            w.Add(new(HealthSeverity.Critical, $"{disk.Model} disk sağlığı: {disk.Health}. Verilerinizi yedekleyin!", $"{disk.Model} health: {disk.Health}. Back up your data!"));
        }

        if (!state.DefenderRealtime)
        {
            w.Add(new(HealthSeverity.Critical, "Defender gerçek zamanlı koruma kapalı.", "Defender real-time protection is off."));
        }

        if (state.GameDvr)
        {
            w.Add(new(HealthSeverity.Info, "Game DVR arka plan kaydı açık; oyunlarda FPS'i düşürebilir.", "Game DVR background recording is on; it can reduce FPS.", "game.dvr"));
        }

        if (state.StartupItems > 8)
        {
            w.Add(new(HealthSeverity.Info, $"{state.StartupItems} başlangıç programı var.", $"{state.StartupItems} startup programs found."));
        }

        return w;
    }

    private static int CountValues(string sub)
    {
        using var a = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(sub);
        using var b = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(sub);
        return (a?.ValueCount ?? 0) + (b?.ValueCount ?? 0);
    }

    [GeneratedRegex(@"\(([^)]+)\)\s*$")]
    private static partial Regex PlanName();
}
