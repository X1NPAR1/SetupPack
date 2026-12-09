using FluentAssertions;
using SetupPack.Performance;
using SetupPack.Reporting;

namespace SetupPack.Tests;

public class PerformanceTests
{
    private static readonly SessionContext Ctx = new("game.exe", 144, false, false, false, false, 30);

    [Fact]
    public void Fps_statistics_match_hand_calculation()
    {
        // 990 frames at 10 ms (100 fps) + 10 frames at 40 ms (25 fps)
        var ft = Enumerable.Repeat(10.0, 990).Concat(Enumerable.Repeat(40.0, 10)).ToList();
        var s = FrameStats.From(ft);
        s.Frames.Should().Be(1000);
        s.AvgFps.Should().BeApproximately(1000 * 1000.0 / 10300, 0.01);
        s.Low1Fps.Should().BeApproximately(25, 0.01);   // slowest 10 frames
        s.Low01Fps.Should().BeApproximately(25, 0.01);  // slowest 1 frame
        s.MinFps.Should().Be(25);
        s.MaxFps.Should().Be(100);
        s.MedianFrameMs.Should().Be(10);
        s.Stutters.Should().Be(10);
    }

    [Fact]
    public void Empty_input_is_safe() => FrameStats.From([]).Should().Be(FrameStats.Empty);

    private static List<MetricSample> Samples(int n, Func<int, MetricSample> f) => Enumerable.Range(0, n).Select(f).ToList();

    private static MetricSample S(int i, double gpu = 70, double core = 50, bool stutter = false, string top = "", double topCpu = 0, double disk = 10, double vram = 50, double cpuTemp = 60, double clock = 4500, double ram = 50)
        => new(i, 100, 30, core, gpu, 60, cpuTemp, clock, vram, ram, disk, stutter, top, topCpu);

    [Fact]
    public void Detects_cpu_bottleneck()
    {
        var f = Analyzer.Analyze(Samples(60, i => S(i, gpu: 60, core: 98)), FrameStats.From(Enumerable.Repeat(10.0, 100).ToList()), Ctx);
        f.Should().Contain(x => x.Kind == FindingKind.CpuBottleneck);
        f.Should().NotContain(x => x.Kind == FindingKind.GpuBottleneck);
    }

    [Fact]
    public void Detects_gpu_bottleneck()
    {
        var f = Analyzer.Analyze(Samples(60, i => S(i, gpu: 99)), FrameStats.From(Enumerable.Repeat(12.0, 100).ToList()), Ctx);
        f.Should().Contain(x => x.Kind == FindingKind.GpuBottleneck);
    }

    [Fact]
    public void Correlates_stutters_with_background_process()
    {
        var f = Analyzer.Analyze(Samples(60, i => i % 10 == 0 ? S(i, stutter: true, top: "chrome", topCpu: 35) : S(i)), FrameStats.From(Enumerable.Repeat(8.0, 100).ToList()), Ctx);
        var finding = f.Should().ContainSingle(x => x.Kind == FindingKind.BackgroundProcess).Subject;
        finding.Tr.Should().Contain("chrome");
        finding.EvidenceEn.Should().Contain("6 of 6");
    }

    [Fact]
    public void Detects_thermal_throttling_vram_disk_refresh_power_and_driver()
    {
        var samples = Samples(60, i => i < 20
            ? S(i, cpuTemp: 95, clock: 3000, vram: 99, stutter: i % 2 == 0, disk: 100)
            : S(i, clock: 4500));
        var ctx = Ctx with { DisplayHz = 60, OnBattery = true, GameOnHdd = true, GpuDriverAgeDays = 400 };
        var kinds = Analyzer.Analyze(samples, FrameStats.From(Enumerable.Repeat(8.0, 100).ToList()), ctx).Select(x => x.Kind).ToList();
        kinds.Should().Contain([FindingKind.ThermalThrottling, FindingKind.VramOverflow, FindingKind.DiskBottleneck, FindingKind.RefreshMismatch, FindingKind.PowerPlan, FindingKind.OldDriver]);
    }

    [Fact]
    public void Healthy_session_has_no_findings()
        => Analyzer.Analyze(Samples(60, i => S(i)), FrameStats.From(Enumerable.Repeat(5.0, 100).ToList()), Ctx).Should().BeEmpty();

    [Fact]
    public void Parses_presentmon_csv()
    {
        var idx = PresentMonSession.ParseHeader("Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,MsBetweenPresents,MsInPresentAPI");
        var e = PresentMonSession.ParseLine("cs2.exe,4242,0x1,DXGI,0,0,6.944,0.1", idx);
        e.Should().Be(new FrameEvent("cs2.exe", 4242, 6.944));
        PresentMonSession.ParseHeader("Application,ProcessID,FrameTime").FrameTime.Should().Be(2);
    }

    [Fact]
    public void Html_report_is_self_contained_and_escaped()
    {
        var html = HtmlReport.Render(new RunReport("Test <Rapor>", new DateTime(2026, 12, 9), [("OS", "Windows 11")], [("Kurulan", "5")],
            [new ReportSection("Tweaks", [new ReportRow("✓ Uygulandı", "Game DVR", "HKCU\\x", "1", "0")])], ["note"]));
        html.Should().Contain("Test &lt;Rapor&gt;").And.Contain("✓ Uygulandı").And.Contain("prefers-color-scheme");
        html.Should().NotContain("http://").And.NotContain("https://");
    }
}

public class SessionPruneTests
{
    [Fact]
    public void Prunes_only_old_session_files()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sp-sessions-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var old = Path.Combine(dir, "old.json");
        var fresh = Path.Combine(dir, "new.json");
        File.WriteAllText(old, "{}");
        File.WriteAllText(fresh, "{}");
        File.SetLastWriteTime(old, DateTime.Now.AddDays(-40));
        SetupPack.Performance.GameMonitor.PruneSessions(30, dir).Should().Be(1);
        File.Exists(fresh).Should().BeTrue();
        File.Exists(old).Should().BeFalse();
        Directory.Delete(dir, true);
    }
}
