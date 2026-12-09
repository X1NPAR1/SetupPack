using System.Management;
using System.Runtime.InteropServices;

namespace SetupPack.Detection;

public sealed record CpuInfo(string Name, int Cores, int Threads, int MaxClockMhz, string Vendor);

public sealed record GpuInfo(string Name, string Vendor, long VramBytes, string DriverVersion, DateTime? DriverDate)
{
    public int DriverAgeDays => DriverDate is { } d ? (int)(DateTime.Now - d).TotalDays : -1;
}

public sealed record RamInfo(long TotalBytes, int ModuleCount, int ConfiguredSpeedMhz, int RatedSpeedMhz)
{
    /// <summary>True when the memory runs clearly below its rated speed (XMP/EXPO probably off).</summary>
    public bool LikelyXmpOff => RatedSpeedMhz > 0 && ConfiguredSpeedMhz > 0 && ConfiguredSpeedMhz + 100 < RatedSpeedMhz;
}

public sealed record DiskInfo(string Model, string MediaType, string BusType, long SizeBytes, string Health);

public sealed record VolumeInfo(string Letter, long TotalBytes, long FreeBytes)
{
    public double FreePercent => TotalBytes == 0 ? 0 : FreeBytes * 100.0 / TotalBytes;
}

public sealed record DisplayInfo(string Name, int Width, int Height, int CurrentHz, int MaxHz)
{
    public bool BelowMaxRefresh => MaxHz > CurrentHz;
}

public sealed record HardwareInfo(
    CpuInfo Cpu,
    IReadOnlyList<GpuInfo> Gpus,
    RamInfo Ram,
    IReadOnlyList<DiskInfo> Disks,
    IReadOnlyList<VolumeInfo> Volumes,
    IReadOnlyList<DisplayInfo> Displays,
    string Motherboard,
    string Bios,
    bool IsLaptop,
    bool OnBattery);

public static class HardwareDetector
{
    public static HardwareInfo Detect()
    {
        return new HardwareInfo(
            Safe(DetectCpu, new CpuInfo("?", 0, Environment.ProcessorCount, 0, "?")),
            Safe(DetectGpus, []),
            Safe(DetectRam, new RamInfo(0, 0, 0, 0)),
            Safe(DetectDisks, []),
            Safe(DetectVolumes, []),
            Safe(DisplayDetector.Detect, []),
            Safe(() => First("Win32_BaseBoard", o => $"{o["Manufacturer"]} {o["Product"]}"), "?"),
            Safe(() => First("Win32_BIOS", o => $"{o["Manufacturer"]} {o["SMBIOSBIOSVersion"]}"), "?"),
            Safe(() => Query("Win32_SystemEnclosure").SelectMany(o => (ushort[]?)o["ChassisTypes"] ?? []).Any(t => t is 8 or 9 or 10 or 14 or 30 or 31 or 32), false),
            Safe(() => Query("Win32_Battery").Any(b => Convert.ToInt32(b["BatteryStatus"]) == 1), false));
    }

    private static CpuInfo DetectCpu()
    {
        var o = Query("Win32_Processor").First();
        return new CpuInfo(
            o["Name"]?.ToString()?.Trim() ?? "?",
            Query("Win32_Processor").Sum(p => Convert.ToInt32(p["NumberOfCores"])),
            Environment.ProcessorCount,
            Convert.ToInt32(o["MaxClockSpeed"]),
            o["Manufacturer"]?.ToString() ?? "?");
    }

    private static List<GpuInfo> DetectGpus()
    {
        var list = new List<GpuInfo>();
        foreach (var o in Query("Win32_VideoController"))
        {
            var name = o["Name"]?.ToString() ?? "?";
            if (name.Contains("Basic Display", StringComparison.OrdinalIgnoreCase) || name.Contains("Remote", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            DateTime? date = null;
            if (o["DriverDate"] is string ds && ds.Length >= 8)
            {
                date = ManagementDateTimeConverter.ToDateTime(ds);
            }

            var vram = Convert.ToInt64(o["AdapterRAM"] ?? 0L);
            vram = Math.Max(vram, GpuVramFromRegistry(name));
            list.Add(new GpuInfo(name, VendorOf(name), vram, o["DriverVersion"]?.ToString() ?? "?", date));
        }

        return list;
    }

    // AdapterRAM is a 32-bit field and caps at 4 GB; the display class key has the real 64-bit value.
    private static long GpuVramFromRegistry(string name)
    {
        using var cls = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        if (cls is null)
        {
            return 0;
        }

        foreach (var sub in cls.GetSubKeyNames().Where(s => s.Length == 4))
        {
            using var k = cls.OpenSubKey(sub);
            if (k?.GetValue("DriverDesc")?.ToString() == name && k.GetValue("HardwareInformation.qwMemorySize") is long q)
            {
                return q;
            }
        }

        return 0;
    }

    public static string VendorOf(string gpuName) =>
        gpuName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || gpuName.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ? "NVIDIA"
        : gpuName.Contains("AMD", StringComparison.OrdinalIgnoreCase) || gpuName.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ? "AMD"
        : gpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? "Intel"
        : "Other";

    private static RamInfo DetectRam()
    {
        var modules = Query("Win32_PhysicalMemory").ToList();
        var total = modules.Sum(m => Convert.ToInt64(m["Capacity"]));
        var configured = modules.Select(m => Convert.ToInt32(m["ConfiguredClockSpeed"] ?? 0)).DefaultIfEmpty(0).Min();
        var rated = modules.Select(m => Convert.ToInt32(m["Speed"] ?? 0)).DefaultIfEmpty(0).Max();
        return new RamInfo(total, modules.Count, configured, rated);
    }

    private static List<DiskInfo> DetectDisks()
    {
        var list = new List<DiskInfo>();
        using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk");
        foreach (var o in searcher.Get().Cast<ManagementObject>())
        {
            var media = Convert.ToInt32(o["MediaType"]) switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", _ => "?" };
            var bus = Convert.ToInt32(o["BusType"]) switch { 17 => "NVMe", 11 => "SATA", 7 => "USB", 10 => "SAS", _ => "?" };
            if (bus == "NVMe")
            {
                media = "SSD";
            }

            var health = Convert.ToInt32(o["HealthStatus"]) switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "?" };
            list.Add(new DiskInfo(o["FriendlyName"]?.ToString() ?? "?", media, bus, Convert.ToInt64(o["Size"]), health));
        }

        return list;
    }

    private static List<VolumeInfo> DetectVolumes() =>
        DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .Select(d => new VolumeInfo(d.Name.TrimEnd('\\'), d.TotalSize, d.AvailableFreeSpace))
            .ToList();

    internal static IEnumerable<ManagementObject> Query(string cls)
    {
        using var searcher = new ManagementObjectSearcher($"SELECT * FROM {cls}");
        return searcher.Get().Cast<ManagementObject>().ToList();
    }

    private static string First(string cls, Func<ManagementObject, string> f) => Query(cls).Select(f).FirstOrDefault()?.Trim() ?? "?";

    private static T Safe<T>(Func<T> f, T fallback)
    {
        try
        {
            return f();
        }
        catch (Exception ex) when (ex is ManagementException or COMException or InvalidOperationException or UnauthorizedAccessException or FormatException or InvalidCastException)
        {
            return fallback;
        }
    }
}
