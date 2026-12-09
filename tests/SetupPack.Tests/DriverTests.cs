using FluentAssertions;
using Xunit.Abstractions;
using SetupPack.Core.Models;
using SetupPack.Core.Platform;
using SetupPack.Installer;

namespace SetupPack.Tests;

public class DriverTests(ITestOutputHelper output)
{
    [Fact]
    public void Parses_windows_update_json()
    {
        var list = DriverService.ParseUpdates("""[{"UpdateId":"abc","Title":"Realtek - Net - 10.1","Manufacturer":"Realtek","DriverClass":"Net","Model":"Realtek PCIe GbE","Date":"2025-03-01","SizeMb":1.4}]""");
        list.Should().ContainSingle().Which.Manufacturer.Should().Be("Realtek");
        DriverService.ParseUpdates("[]").Should().BeEmpty();
        DriverService.ParseUpdates(string.Empty).Should().BeEmpty();
    }

    [Theory]
    [InlineData("NVIDIA", "nvidiaapp")]
    [InlineData("AMD", "amdadrenalin")]
    [InlineData("Intel", "intelarc")]
    public void Gpu_vendor_maps_to_official_catalog_app(string vendor, string appId)
    {
        var advice = DriverService.AdviceFor(vendor)!;
        advice.AppId.Should().Be(appId);
        AppCatalog.Load(Path.Combine(InstallerTests.CatalogDir, "apps.json")).Find(appId).Should().NotBeNull();
        DriverService.AdviceFor("Other").Should().BeNull();
    }

    [Fact]
    public void Problem_code_28_is_missing_driver()
    {
        new ProblemDevice("x", "id", "Net", 28).MissingDriver.Should().BeTrue();
        new ProblemDevice("x", "id", "Net", 43).Reason("en").Should().Contain("43");
    }

    [Fact]
    [Trait("Category", "RealMachine")]
    public async Task Real_windows_update_driver_search_and_device_scan()
    {
        var devices = DriverService.ProblemDevices();
        output.WriteLine($"problem devices: {devices.Count}");
        devices.ForEach(d => output.WriteLine($"  {d.Name} [{d.Class}] code {d.ErrorCode}"));
        var updates = await new DriverService(new ProcessRunner()).SearchWindowsUpdateAsync();
        output.WriteLine($"WU driver updates: {updates.Count}");
        updates.ForEach(u => output.WriteLine($"  {u.Title} ({u.SizeMb} MB)"));
        updates.Where(u => u.UpdateId.Length == 0 || u.Title.Length == 0).Should().BeEmpty();
    }

    [Fact]
    public void Catalog_storage_estimates_are_positive()
    {
        var c = AppCatalog.Load(Path.Combine(InstallerTests.CatalogDir, "apps.json"));
        c.Apps.Should().OnlyContain(a => a.EstimatedDiskMb > 0);
        c.Apps.Where(a => a.Popular).Select(a => a.Id).Should().Contain(["steam", "epic", "riot", "lol", "discord"]);
    }
}
