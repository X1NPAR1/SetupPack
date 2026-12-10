using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SetupPack.Performance;

/// <summary>Live GPU readings for every vendor.</summary>
public sealed record GpuReading(double TempC, double FanRpm, double VramUsedBytes, double VramTotalBytes)
{
    public double VramUsedPct => VramTotalBytes > 0 ? Math.Min(100, VramUsedBytes * 100 / VramTotalBytes) : 0;
}

/// <summary>
/// GPU temperature and fan speed come from the same WDDM 2.4+ kernel query Task Manager uses
/// (D3DKMTQueryAdapterInfo / KMTQAITYPE_ADAPTERPERFDATA), so NVIDIA, AMD and Intel all work without a driver
/// or vendor tool. VRAM use comes from the "GPU Adapter Memory" counter, the size from the display driver's registry key.
/// CPU temperature has no such API and is not read (it would need a kernel driver, which anti-cheat flags).
/// </summary>
public static class GpuSensors
{
    private const int AdapterPerfData = 62;

    public static GpuReading Read()
    {
        var (temp, fan) = PerfData();
        return new GpuReading(temp, fan, DedicatedUsage(), DedicatedTotal());
    }

    /// <summary>Hottest adapter's temperature in °C and its fan RPM; (0, 0) when the driver does not report them.</summary>
    public static (double TempC, double FanRpm) PerfData()
    {
        var e = new EnumAdapters2();
        try
        {
            if (D3DKMTEnumAdapters2(ref e) != 0 || e.NumAdapters == 0)
            {
                return (0, 0);
            }

            var size = Marshal.SizeOf<AdapterInfo>();
            e.Adapters = Marshal.AllocHGlobal(size * (int)e.NumAdapters);
            if (D3DKMTEnumAdapters2(ref e) != 0)
            {
                return (0, 0);
            }

            double best = 0, rpm = 0;
            for (var i = 0; i < e.NumAdapters; i++)
            {
                var a = Marshal.PtrToStructure<AdapterInfo>(e.Adapters + (i * size));
                var perf = new AdapterPerfDataStruct();
                var buf = Marshal.AllocHGlobal(Marshal.SizeOf<AdapterPerfDataStruct>());
                try
                {
                    Marshal.StructureToPtr(perf, buf, false);
                    var q = new QueryAdapterInfo { Adapter = a.Adapter, Type = AdapterPerfData, Data = buf, DataSize = (uint)Marshal.SizeOf<AdapterPerfDataStruct>() };
                    if (D3DKMTQueryAdapterInfo(ref q) == 0)
                    {
                        perf = Marshal.PtrToStructure<AdapterPerfDataStruct>(buf);
                        var c = perf.Temperature / 10.0; // deci-Celsius
                        if (c is > 0 and < 150 && c > best)
                        {
                            best = c;
                            rpm = perf.FanRpm;
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                    var close = new CloseAdapter { Adapter = a.Adapter };
                    _ = D3DKMTCloseAdapter(ref close);
                }
            }

            return (best, rpm);
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            return (0, 0); // Windows before 10 1803
        }
        finally
        {
            if (e.Adapters != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(e.Adapters);
            }
        }
    }

    /// <summary>Dedicated VRAM in use on the busiest adapter, bytes.</summary>
    public static double DedicatedUsage()
    {
        try
        {
            var cat = new PerformanceCounterCategory("GPU Adapter Memory");
            double max = 0;
            foreach (var inst in cat.GetInstanceNames())
            {
                using var c = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", inst, readOnly: true);
                max = Math.Max(max, c.RawValue);
            }

            return max;
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>Largest dedicated VRAM size any display driver reports, bytes.</summary>
    public static double DedicatedTotal()
    {
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            double max = 0;
            foreach (var sub in cls?.GetSubKeyNames() ?? [])
            {
                try
                {
                    using var k = cls!.OpenSubKey(sub);
                    max = Math.Max(max, k?.GetValue("HardwareInformation.qwMemorySize") switch
                    {
                        long l => l,
                        byte[] { Length: 8 } b => BitConverter.ToInt64(b),
                        byte[] { Length: 4 } b => BitConverter.ToUInt32(b),
                        int i => (uint)i,
                        _ => 0,
                    });
                }
                catch (System.Security.SecurityException)
                {
                    // "Properties" and similar subkeys are locked
                }
            }

            return max;
        }
        catch (System.Security.SecurityException)
        {
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdapterInfo
    {
        public uint Adapter;
        public long Luid;
        public uint NumOfSources;
        public int PrecisePresentRegionsPreferred;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EnumAdapters2
    {
        public uint NumAdapters;
        public IntPtr Adapters;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct QueryAdapterInfo
    {
        public uint Adapter;
        public int Type;
        public IntPtr Data;
        public uint DataSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CloseAdapter
    {
        public uint Adapter;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdapterPerfDataStruct
    {
        public uint PhysicalAdapterIndex;
        public ulong MemoryFrequency;
        public ulong MaxMemoryFrequency;
        public ulong MaxMemoryFrequencyOC;
        public ulong MemoryBandwidth;
        public ulong PcieBandwidth;
        public uint FanRpm;
        public uint Power;
        public uint Temperature;
        public byte PowerStateOverride;
    }

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTEnumAdapters2(ref EnumAdapters2 e);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTQueryAdapterInfo(ref QueryAdapterInfo q);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTCloseAdapter(ref CloseAdapter c);
}
