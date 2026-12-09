using FluentAssertions;
using SetupPack.Detection;

namespace SetupPack.Tests;

public class DetectionTests
{
    [Theory]
    [InlineData("Windows 10 Pro", "Professional", "23H2", 22631, 11, "Windows 11 Pro")]
    [InlineData("Windows 10 Home", "Core", "24H2", 26100, 11, "Windows 11 Home")]
    [InlineData("Windows 10 Pro", "Professional", "22H2", 19045, 10, "Windows 10 Pro")]
    [InlineData("Windows 10 Home", "Core", "22H2", 19045, 10, "Windows 10 Home")]
    [InlineData("Windows 10 Enterprise LTSC 2021", "EnterpriseS", "21H2", 19044, 10, "Windows 10 Enterprise LTSC")]
    [InlineData("Windows 10 Education", "Education", "", 22000, 11, "Windows 11 Education")]
    public void Registry_says_Windows10_but_build_decides(string product, string edition, string display, int build, int major, string expected)
    {
        var os = OsInfo.FromRaw(product, edition, display, build, 1, "x64");
        os.Major.Should().Be(major);
        os.Name.Should().Be(expected);
    }

    [Theory]
    [InlineData("Core", false)]
    [InlineData("CoreSingleLanguage", false)]
    [InlineData("Professional", true)]
    [InlineData("Enterprise", true)]
    [InlineData("Education", true)]
    public void Home_has_no_group_policy_editor(string edition, bool gpo)
        => OsInfo.FromRaw("Windows 10", edition, "23H2", 22631, 0, "x64").HasGroupPolicyEditor.Should().Be(gpo);

    [Theory]
    [InlineData(26100, "24H2")]
    [InlineData(22631, "23H2")]
    [InlineData(19045, "22H2")]
    public void Version_name_falls_back_to_build(int build, string name)
        => OsInfo.FromRaw("Windows 10 Pro", "Professional", "", build, 0, "x64").DisplayVersion.Should().Be(name);

    [Fact]
    public void Ram_below_rated_speed_flags_xmp()
    {
        new RamInfo(32L << 30, 2, 2133, 3600).LikelyXmpOff.Should().BeTrue();
        new RamInfo(32L << 30, 2, 3600, 3600).LikelyXmpOff.Should().BeFalse();
    }

    [Fact]
    public void Evaluate_reports_low_refresh_xmp_and_low_disk()
    {
        var hw = new HardwareInfo(
            new CpuInfo("cpu", 8, 16, 4000, "x"),
            [new GpuInfo("NVIDIA GeForce RTX 4070", "NVIDIA", 12L << 30, "1", DateTime.Now.AddDays(-400))],
            new RamInfo(16L << 30, 2, 2400, 3200),
            [],
            [new VolumeInfo("C:", 100, 3)],
            [new DisplayInfo("Mon", 2560, 1440, 60, 165)],
            "mb", "bios", false, false);
        var state = new SystemState("Balanced", true, false, false, true, true, 2);
        var w = SystemInspector.Evaluate(hw, state);
        w.Should().Contain(x => x.FixTweakId == "display.maxrefresh");
        w.Should().Contain(x => x.En.Contains("XMP"));
        w.Should().Contain(x => x.Severity == HealthSeverity.Critical && x.FixTweakId == "storage.cleanup");
        w.Should().Contain(x => x.En.Contains("driver"));
        new SystemReport(OsInfo.FromRaw("W", "Core", "x", 19045, 0, "x64"), hw, state, w).HealthScore.Should().BeLessThan(80);
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 3060", "NVIDIA")]
    [InlineData("AMD Radeon RX 7800 XT", "AMD")]
    [InlineData("Intel(R) UHD Graphics 770", "Intel")]
    public void Gpu_vendor(string name, string vendor) => HardwareDetector.VendorOf(name).Should().Be(vendor);
}
