using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SetupPack.Performance;

/// <summary>
/// Samples CPU / GPU / RAM / disk through Windows performance counters once per call (~1 s cadence).
/// GPU temperature and VRAM come from <see cref="GpuSensors"/>; CPU temperature needs a kernel driver and is reported as 0 (unknown).
/// </summary>
public sealed class SystemSampler : IDisposable
{
    private readonly PerformanceCounter? _cpuTotal;
    private readonly List<PerformanceCounter> _cores = [];
    private readonly PerformanceCounter? _cpuPerf;
    private readonly PerformanceCounter? _diskIdle;
    private readonly int _baseMhz;
    private readonly Dictionary<int, TimeSpan> _procCpu = [];
    private DateTime _lastProcSample = DateTime.UtcNow;

    public SystemSampler(int baseMhz)
    {
        _baseMhz = baseMhz;
        _cpuTotal = TryCounter("Processor Information", "% Processor Utility", "_Total");
        _cpuPerf = TryCounter("Processor Information", "% Processor Performance", "_Total");
        _diskIdle = TryCounter("PhysicalDisk", "% Idle Time", "_Total");
        try
        {
            var cat = new PerformanceCounterCategory("Processor Information");
            foreach (var inst in cat.GetInstanceNames().Where(i => !i.Contains("_Total", StringComparison.Ordinal)))
            {
                _cores.Add(new PerformanceCounter("Processor Information", "% Processor Utility", inst));
            }
        }
        catch (InvalidOperationException)
        {
        }
    }

    public MetricSample Sample(double seconds, double fps, bool stutter, IReadOnlySet<int> excludePids)
    {
        var cores = _cores.Select(c => Math.Min(100, Next(c))).ToList();
        var (top, topCpu) = TopProcess(excludePids);
        var gpu = GpuSensors.Read();
        return new MetricSample(
            seconds,
            fps,
            Math.Min(100, Next(_cpuTotal)),
            cores.Count > 0 ? cores.Max() : 0,
            GpuUtilization(),
            gpu.TempC,
            0,
            _baseMhz * Next(_cpuPerf) / 100.0,
            gpu.VramUsedPct,
            RamUsedPercent(),
            Math.Clamp(100 - Next(_diskIdle), 0, 100),
            stutter,
            top,
            topCpu);
    }

    public static double GpuUtilization()
    {
        try
        {
            var cat = new PerformanceCounterCategory("GPU Engine");
            var per = new Dictionary<string, double>();
            foreach (var inst in cat.GetInstanceNames().Where(i => i.EndsWith("engtype_3D", StringComparison.Ordinal)))
            {
                using var c = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst);
                c.NextValue();
                Thread.Sleep(5);
                var luid = inst[(inst.IndexOf("luid_", StringComparison.Ordinal) + 5)..];
                luid = luid[..luid.IndexOf("_phys", StringComparison.Ordinal)];
                per[luid] = per.GetValueOrDefault(luid) + c.NextValue();
            }

            return per.Count == 0 ? 0 : Math.Min(100, per.Values.Max());
        }
        catch (InvalidOperationException)
        {
            return 0;
        }
    }

    public static double RamUsedPercent()
    {
        var m = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref m) ? m.MemoryLoad : 0;
    }

    public void Dispose()
    {
        _cpuTotal?.Dispose();
        _cpuPerf?.Dispose();
        _diskIdle?.Dispose();
        _cores.ForEach(c => c.Dispose());
    }

    private (string Name, double Cpu) TopProcess(IReadOnlySet<int> exclude)
    {
        var now = DateTime.UtcNow;
        var elapsed = (now - _lastProcSample).TotalMilliseconds * Environment.ProcessorCount;
        _lastProcSample = now;
        string best = string.Empty;
        double bestCpu = 0;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.Id == 0 || exclude.Contains(p.Id))
                    {
                        continue;
                    }

                    var t = p.TotalProcessorTime;
                    if (_procCpu.TryGetValue(p.Id, out var prev) && elapsed > 0)
                    {
                        var cpu = (t - prev).TotalMilliseconds * 100 / elapsed;
                        if (cpu > bestCpu && p.ProcessName != "Idle")
                        {
                            (best, bestCpu) = (p.ProcessName, cpu);
                        }
                    }

                    _procCpu[p.Id] = t;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                {
                }
            }
        }

        return (best, bestCpu);
    }

    private static PerformanceCounter? TryCounter(string cat, string counter, string inst)
    {
        try
        {
            var c = new PerformanceCounter(cat, counter, inst);
            c.NextValue();
            return c;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static double Next(PerformanceCounter? c) => c is null ? 0 : c.NextValue();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }
}
