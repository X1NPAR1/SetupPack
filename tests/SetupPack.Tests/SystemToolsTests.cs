using FluentAssertions;
using Xunit.Abstractions;
using SetupPack.Core.Platform;
using SetupPack.Tweaks;

namespace SetupPack.Tests;

public class SystemToolsTests(ITestOutputHelper output)
{
    [Fact]
    public void Finds_largest_files_in_order()
    {
        var root = Path.Combine(Path.GetTempPath(), "sp-large-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        File.WriteAllBytes(Path.Combine(root, "a.bin"), new byte[3000]);
        File.WriteAllBytes(Path.Combine(root, "sub", "b.bin"), new byte[9000]);
        File.WriteAllBytes(Path.Combine(root, "c.bin"), new byte[6000]);
        File.WriteAllBytes(Path.Combine(root, "tiny.bin"), new byte[10]);
        var r = SystemTools.FindLargeFiles(root, top: 2, minBytes: 100);
        r.Select(f => Path.GetFileName(f.Path)).Should().Equal("b.bin", "c.bin");
        Directory.Delete(root, true);
    }

    [Fact]
    public void Parses_battery_report_xml()
    {
        const string xml = """
            <BatteryReport xmlns="http://schemas.microsoft.com/battery/2012">
              <Batteries>
                <Battery><Id>DELL 1VX1H</Id><DesignCapacity>56000</DesignCapacity><FullChargeCapacity>44800</FullChargeCapacity><CycleCount>312</CycleCount></Battery>
              </Batteries>
            </BatteryReport>
            """;
        var b = SystemTools.ParseBatteryReport(xml).Single();
        b.WearPercent.Should().BeApproximately(20, 0.01);
        b.HealthPercent.Should().BeApproximately(80, 0.01);
        b.CycleCount.Should().Be(312);
        SystemTools.ParseBatteryReport("<BatteryReport><Batteries/></BatteryReport>").Should().BeEmpty("desktops have no battery");
    }

    [Fact]
    [Trait("Category", "RealMachine")]
    public async Task Real_battery_report_and_large_files()
    {
        var b = await SystemTools.BatteryAsync(new ProcessRunner());
        output.WriteLine($"batteries: {b.Count}");
        var files = SystemTools.FindLargeFiles(Path.GetTempPath(), 5, 1024 * 1024);
        files.ForEach(f => output.WriteLine($"{f.Bytes / 1048576.0:0} MB {Path.GetFileName(f.Path)}"));
        files.Should().BeInDescendingOrder(f => f.Bytes);
    }

    [Fact]
    [Trait("Category", "RealSystem")]
    public async Task Maintenance_task_create_query_delete()
    {
        if (Environment.GetEnvironmentVariable("SP_REAL_ADMIN") != "1")
        {
            return;
        }

        var r = new ProcessRunner();
        (await SystemTools.EnableMaintenanceAsync(r, @"C:\Program Files\SetupPack\SetupPack.exe")).Should().BeTrue();
        (await SystemTools.IsMaintenanceEnabledAsync(r)).Should().BeTrue();
        (await SystemTools.DisableMaintenanceAsync(r)).Should().BeTrue();
        (await SystemTools.IsMaintenanceEnabledAsync(r)).Should().BeFalse();
    }
}
