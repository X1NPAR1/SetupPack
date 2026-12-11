using System.Management;
using SetupPack.Core.Abstractions;

namespace SetupPack.Tweaks;

public enum HealthState
{
    Ok,
    Warning,
    Problem,
    Skipped,
}

public sealed record HealthItem(string Id, HealthState State, string Detail);

/// <summary>
/// "General check" after crashes: system file and component store integrity (sfc /verifyonly, DISM /CheckHealth),
/// file system dirty bit, and physical disk health. Read-only: nothing is repaired without the user asking.
/// </summary>
public sealed class HealthCheck(IProcessRunner runner)
{
    public static readonly string[] Steps = ["disk", "dirty", "dism", "sfc"];

    public async Task<List<HealthItem>> RunAsync(bool admin, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var items = new List<HealthItem>();
        progress?.Report("disk");
        items.Add(DiskHealth());

        progress?.Report("dirty");
        items.Add(DirtyBit());

        if (!admin)
        {
            items.Add(new HealthItem("dism", HealthState.Skipped, string.Empty));
            items.Add(new HealthItem("sfc", HealthState.Skipped, string.Empty));
            return items;
        }

        progress?.Report("dism");
        var dism = await runner.RunAsync("dism.exe", "/Online /Cleanup-Image /CheckHealth /English", null, ct).ConfigureAwait(false);
        items.Add(new HealthItem("dism", DismState(dism.ExitCode, dism.StdOut), LastLine(dism.StdOut)));

        progress?.Report("sfc");
        var sfc = await runner.RunAsync("sfc.exe", "/verifyonly", null, ct).ConfigureAwait(false);
        items.Add(new HealthItem("sfc", sfc.ExitCode == 0 ? HealthState.Ok : HealthState.Problem, $"exit {sfc.ExitCode}"));
        return items;
    }

    /// <summary>Volumes Windows marked as needing chkdsk (Win32_Volume.DirtyBitSet).</summary>
    public static HealthItem DirtyBit()
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT DriveLetter, DirtyBitSet FROM Win32_Volume WHERE DriveType = 3 AND DriveLetter IS NOT NULL");
            var dirty = s.Get().Cast<ManagementObject>().Where(o => o["DirtyBitSet"] is true).Select(o => o["DriveLetter"]?.ToString()).ToList();
            return new HealthItem("dirty", dirty.Count == 0 ? HealthState.Ok : HealthState.Problem, string.Join(", ", dirty));
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return new HealthItem("dirty", HealthState.Skipped, ex.Message);
        }
    }

    public static HealthState DismState(int exitCode, string output) =>
        exitCode != 0 ? HealthState.Problem
        : output.Contains("No component store corruption detected", StringComparison.OrdinalIgnoreCase) ? HealthState.Ok
        : output.Contains("repairable", StringComparison.OrdinalIgnoreCase) ? HealthState.Warning
        : HealthState.Ok;

    private static string LastLine(string s) => s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? string.Empty;

    /// <summary>Windows Storage health of every physical disk (MSFT_PhysicalDisk.HealthStatus: 0 healthy, 1 warning, 2 unhealthy).</summary>
    public static HealthItem DiskHealth()
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, HealthStatus FROM MSFT_PhysicalDisk");
            var disks = s.Get().Cast<ManagementObject>().Select(o => (Name: o["FriendlyName"]?.ToString() ?? "?", Health: Convert.ToInt32(o["HealthStatus"], System.Globalization.CultureInfo.InvariantCulture))).ToList();
            var worst = disks.Count == 0 ? 0 : disks.Max(d => d.Health);
            var detail = string.Join(", ", disks.Select(d => $"{d.Name}: {(d.Health switch { 0 => "OK", 1 => "!", _ => "✗" })}"));
            return new HealthItem("disk", worst switch { 0 => HealthState.Ok, 1 => HealthState.Warning, _ => HealthState.Problem }, detail);
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidCastException)
        {
            return new HealthItem("disk", HealthState.Skipped, ex.Message);
        }
    }
}
