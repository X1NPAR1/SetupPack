using FluentAssertions;
using SetupPack.Performance;
using Xunit.Abstractions;

namespace SetupPack.Tests;

public class GpuSensorTests(ITestOutputHelper output)
{
    [Fact]
    public void Reads_real_gpu_without_throwing_and_values_are_sane()
    {
        var r = GpuSensors.Read();
        output.WriteLine($"temp {r.TempC} °C, fan {r.FanRpm} rpm, vram {r.VramUsedBytes / 1048576:0} / {r.VramTotalBytes / 1048576:0} MB ({r.VramUsedPct:0}%)");
        r.TempC.Should().BeInRange(0, 150);
        r.VramUsedPct.Should().BeInRange(0, 100);
        if (Environment.GetEnvironmentVariable("CI") is null)
        {
            // this PC has a discrete GPU with a WDDM 2.4+ driver
            r.TempC.Should().BeGreaterThan(10);
            r.VramTotalBytes.Should().BeGreaterThan(1L << 30);
        }
    }
}
