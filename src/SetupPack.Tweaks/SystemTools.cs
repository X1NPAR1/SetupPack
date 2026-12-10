using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using SetupPack.Core.Abstractions;

namespace SetupPack.Tweaks;

public sealed record LargeFile(string Path, long Bytes, DateTime Modified);

public sealed record BatteryHealth(string Name, long DesignMwh, long FullMwh, int CycleCount)
{
    /// <summary>Capacity lost compared with the factory design capacity.</summary>
    public double WearPercent => DesignMwh <= 0 ? 0 : Math.Max(0, (DesignMwh - FullMwh) * 100.0 / DesignMwh);

    public double HealthPercent => 100 - WearPercent;
}

public static partial class SystemTools
{
    /// <summary>The biggest files under a folder (skips system/reparse folders and inaccessible paths).</summary>
    public static List<LargeFile> FindLargeFiles(string root, int top = 50, long minBytes = 100L * 1024 * 1024, CancellationToken ct = default)
    {
        var heap = new PriorityQueue<LargeFile, long>();
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Offline,
        };
        foreach (var f in new DirectoryInfo(root).EnumerateFiles("*", options))
        {
            ct.ThrowIfCancellationRequested();
            long len;
            try
            {
                len = f.Length;
            }
            catch (IOException)
            {
                continue;
            }

            if (len < minBytes)
            {
                continue;
            }

            heap.Enqueue(new LargeFile(f.FullName, len, f.LastWriteTime), len);
            if (heap.Count > top)
            {
                heap.Dequeue(); // drop the smallest
            }
        }

        var list = new List<LargeFile>();
        while (heap.Count > 0)
        {
            list.Add(heap.Dequeue());
        }

        list.Reverse();
        return list;
    }

    /// <summary>Generates Windows' battery report (powercfg /batteryreport /xml) and reads design vs full capacity.</summary>
    public static async Task<List<BatteryHealth>> BatteryAsync(IProcessRunner runner, CancellationToken ct = default)
    {
        var xml = Path.Combine(Path.GetTempPath(), $"sp-battery-{Guid.NewGuid():N}.xml");
        try
        {
            await runner.RunAsync("powercfg", $"/batteryreport /xml /output \"{xml}\"", null, ct).ConfigureAwait(false);
            return File.Exists(xml) ? ParseBatteryReport(await File.ReadAllTextAsync(xml, ct).ConfigureAwait(false)) : [];
        }
        finally
        {
            File.Delete(xml);
        }
    }

    public static List<BatteryHealth> ParseBatteryReport(string xml)
    {
        var doc = System.Xml.Linq.XDocument.Parse(xml);
        return doc.Descendants().Where(e => e.Name.LocalName == "Battery").Select(b =>
        {
            string V(string n) => b.Elements().FirstOrDefault(e => e.Name.LocalName == n)?.Value ?? "0";
            return new BatteryHealth(
                V("Id").Trim(),
                long.TryParse(V("DesignCapacity"), out var d) ? d : 0,
                long.TryParse(V("FullChargeCapacity"), out var f) ? f : 0,
                int.TryParse(V("CycleCount"), out var c) ? c : 0);
        }).Where(b => b.DesignMwh > 0).ToList();
    }

    // ---------- weekly maintenance (Task Scheduler) ----------
    public const string MaintenanceTask = "SetupPack Weekly Maintenance";

    /// <summary>Creates a weekly task (Sunday 12:00, runs late if missed) that starts "SetupPack.exe --maintenance".</summary>
    public static async Task<bool> EnableMaintenanceAsync(IProcessRunner runner, string exePath, CancellationToken ct = default)
    {
        var tr = $"\\\"{exePath}\\\" --maintenance";
        var r = await runner.RunAsync("schtasks", $"/Create /F /TN \"{MaintenanceTask}\" /SC WEEKLY /D SUN /ST 12:00 /RL HIGHEST /TR \"{tr}\"", null, ct).ConfigureAwait(false);
        if (!r.Success)
        {
            return false;
        }

        // let it run as soon as possible after a missed start (PC was off on Sunday)
        await runner.RunAsync("powershell", $"-NoProfile -Command \"$s = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries; Set-ScheduledTask -TaskName '{MaintenanceTask}' -Settings $s | Out-Null\"", null, ct).ConfigureAwait(false);
        return true;
    }

    public static async Task<bool> DisableMaintenanceAsync(IProcessRunner runner, CancellationToken ct = default) =>
        (await runner.RunAsync("schtasks", $"/Delete /F /TN \"{MaintenanceTask}\"", null, ct).ConfigureAwait(false)).Success;

    public static async Task<bool> IsMaintenanceEnabledAsync(IProcessRunner runner, CancellationToken ct = default) =>
        (await runner.RunAsync("schtasks", $"/Query /TN \"{MaintenanceTask}\"", null, ct).ConfigureAwait(false)).Success;

    public static void OpenInExplorer(string file) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
}
