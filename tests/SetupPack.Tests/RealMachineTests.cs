using System.Text.Json;
using FluentAssertions;
using Xunit.Abstractions;
using SetupPack.Core.Platform;
using SetupPack.Detection;

namespace SetupPack.Tests;

/// <summary>Read-only checks against the machine running the tests.</summary>
[Trait("Category", "RealMachine")]
public class RealMachineTests(ITestOutputHelper output)
{
    [Fact]
    public void Inspects_this_machine()
    {
        var report = SystemInspector.Inspect(new WindowsRegistry());
        output.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        report.Os.Build.Should().BeGreaterThan(10000);
        report.Os.Name.Should().StartWith("Windows");
        report.Hardware.Cpu.Name.Should().NotBe("?");
        report.Hardware.Ram.TotalBytes.Should().BeGreaterThan(1L << 30);
        report.Hardware.Volumes.Should().NotBeEmpty();
        report.Hardware.Displays.Should().NotBeEmpty();
        InstalledSoftware.List().Should().NotBeEmpty();
    }
}
