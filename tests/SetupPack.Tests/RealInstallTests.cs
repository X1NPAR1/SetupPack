using FluentAssertions;
using Xunit.Abstractions;
using SetupPack.Core.Models;
using SetupPack.Core.Platform;
using SetupPack.Detection;
using SetupPack.Installer;

namespace SetupPack.Tests;

/// <summary>
/// Installs 7-Zip through the real queue + winget, checks detection, then uninstalls it.
/// Opt-in: set SP_REAL=1 and run elevated.
/// </summary>
[Trait("Category", "RealSystem")]
public class RealInstallTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Installs_and_removes_7zip()
    {
        if (Environment.GetEnvironmentVariable("SP_REAL") != "1")
        {
            return;
        }

        var catalog = AppCatalog.Load(Path.Combine(InstallerTests.CatalogDir, "apps.json"));
        var item = catalog.Find("7zip")!;
        var names = () => (IReadOnlyList<string>)InstalledSoftware.List().Select(p => p.Name).ToList();
        InstallQueue.IsInstalled(item, names()).Should().BeFalse("test requires 7-Zip to be absent");

        var winget = new WingetClient(new ProcessRunner());
        var queue = new InstallQueue(new WingetPackageInstaller(winget), names);
        var percents = new List<double>();
        queue.JobChanged += j => percents.Add(queue.Tracker.Snapshot().Percent);
        queue.Plan([item], catalog);
        await queue.RunAsync(CancellationToken.None);

        var job = queue.Jobs.Single();
        output.WriteLine($"status={job.Status} detail={job.Detail} updates={percents.Count} [{string.Join(",", percents.Select(p => p.ToString("0")))}]");
        job.Status.Should().Be(InstallStatus.Completed);
        InstallQueue.IsInstalled(item, names()).Should().BeTrue();
        percents.Last().Should().Be(100);

        var removed = await winget.UninstallAsync(item.WingetId);
        output.WriteLine(removed.Log);
        InstallQueue.IsInstalled(item, names()).Should().BeFalse("7-Zip must be removed again");
    }
}

