using FluentAssertions;
using SetupPack.Core.Models;
using SetupPack.Installer;

namespace SetupPack.Tests;

public class InstallerTests
{
    public static string CatalogDir => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog"));

    private static AppItem App(string id, params string[] deps) =>
        new() { Id = id, Name = id, Category = "c", WingetId = "w." + id, DependsOn = deps, SizeMb = 10 };

    [Fact]
    public void Dependencies_come_first_and_are_added()
    {
        var catalog = new AppCatalog([App("vc"), App("java"), App("mc", "java"), App("game", "vc", "mc")], []);
        var order = DependencySorter.Sort([catalog.Find("game")!], catalog).Select(a => a.Id).ToList();
        order.Should().HaveCount(4);
        order.IndexOf("vc").Should().BeLessThan(order.IndexOf("game"));
        order.IndexOf("java").Should().BeLessThan(order.IndexOf("mc"));
        order.IndexOf("mc").Should().BeLessThan(order.IndexOf("game"));
    }

    [Fact]
    public void Cycle_is_rejected()
    {
        var catalog = new AppCatalog([App("a", "b"), App("b", "a")], []);
        var act = () => DependencySorter.Sort([catalog.Find("a")!], catalog);
        act.Should().Throw<InvalidOperationException>().WithMessage("*cycle*");
    }

    [Fact]
    public void Tracker_computes_percent_speed_and_eta()
    {
        var now = new DateTime(2026, 1, 1);
        var t = new ProgressTracker(() => now);
        t.Add("a", 100);
        t.Add("b", 100);
        t.Snapshot().Percent.Should().Be(0);
        now = now.AddSeconds(10);
        t.Report("a", 0.5, "A");
        var s = t.Snapshot();
        s.Percent.Should().BeApproximately(25, 0.01);
        s.SpeedMbPerSec.Should().BeApproximately(5, 0.01);
        s.Remaining!.Value.TotalSeconds.Should().BeApproximately(30, 0.5);
        s.CurrentItem.Should().Be("A");
        now = now.AddSeconds(10);
        t.Report("a", 1);
        t.Report("b", 1);
        var end = t.Snapshot();
        end.Percent.Should().Be(100);
        end.Remaining.Should().Be(TimeSpan.Zero);
        end.CompletedItems.Should().Be(2);
    }

    [Fact]
    public void Eta_stays_realistic_when_speed_drops_during_install_phase()
    {
        var now = new DateTime(2026, 1, 1);
        var t = new ProgressTracker(() => now);
        t.Add("a", 100);
        t.Add("b", 100);
        t.Snapshot().Remaining.Should().BeNull("no estimate before warm-up");
        now = now.AddSeconds(1);
        t.Report("a", 0.1);
        t.Snapshot().Remaining.Should().BeNull("still warming up");

        // 50 MB in 10 s, then 60 s with no traffic (installer running)
        now = now.AddSeconds(9);
        t.Report("a", 0.5);
        var first = t.Snapshot().Remaining!.Value.TotalSeconds;
        first.Should().BeApproximately(30, 1);
        for (var i = 0; i < 60; i++)
        {
            now = now.AddSeconds(1);
            var r = t.Snapshot().Remaining;
            r.Should().NotBeNull();
            r!.Value.Should().BeLessThan(TimeSpan.FromMinutes(10), "the old instantaneous-speed ETA grew towards 24 h here");
        }
    }

    [Fact]
    public void Eta_freezes_while_paused_and_excludes_paused_time()
    {
        var now = new DateTime(2026, 1, 1);
        var t = new ProgressTracker(() => now);
        t.Add("a", 100);
        t.Snapshot();
        now = now.AddSeconds(10);
        t.Report("a", 0.5);
        var before = t.Snapshot().Remaining;
        t.SetPaused(true);
        now = now.AddMinutes(30);
        t.Snapshot().Remaining.Should().Be(before);
        t.SetPaused(false);
        now = now.AddSeconds(1);
        t.Snapshot().Remaining!.Value.TotalSeconds.Should().BeLessThan(15, "30 paused minutes must not slow the average rate");
    }

    [Theory]
    [InlineData("  ██████████▒▒▒▒  12.5 MB / 45.0 MB", 12.5, 45.0)]
    [InlineData("  ███  512 KB / 2.00 MB", 0.5, 2.0)]
    [InlineData("  █████  1.50 GB / 3.00 GB", 1536, 3072)]
    [InlineData("  ██████▒▒▒▒  42%", 42, 100)]
    public void Parses_winget_progress(string line, double done, double total)
    {
        double d = -1, t = -1;
        WingetClient.ParseProgress(line, (a, b) => (d, t) = (a, b)).Should().BeTrue();
        d.Should().BeApproximately(done, 0.01);
        t.Should().BeApproximately(total, 0.01);
    }

    [Theory]
    [InlineData(0, WingetOutcome.Installed)]
    [InlineData(unchecked((int)0x8A15002B), WingetOutcome.AlreadyInstalled)]
    [InlineData(unchecked((int)0x8A150109), WingetOutcome.RebootRequired)]
    [InlineData(3010, WingetOutcome.RebootRequired)]
    [InlineData(1603, WingetOutcome.Failed)]
    public void Classifies_exit_codes(int code, WingetOutcome outcome) => WingetClient.Classify(code).Should().Be(outcome);

    [Fact]
    public async Task Queue_skips_installed_retries_and_reports()
    {
        var catalog = new AppCatalog(
        [
            App("ok") with { Detect = "^NotThere$" },
            App("present") with { Detect = "^7-Zip" },
            App("flaky"),
            App("broken"),
        ], []);
        var fake = new FakeInstaller();
        var q = new InstallQueue(fake, () => ["7-Zip 24.08 (x64)"]) { BaseDelay = TimeSpan.Zero };
        q.Plan(catalog.Apps, catalog);
        await q.RunAsync(CancellationToken.None);

        q.Jobs.Single(j => j.Item.Id == "ok").Status.Should().Be(InstallStatus.Completed);
        q.Jobs.Single(j => j.Item.Id == "present").Status.Should().Be(InstallStatus.Skipped);
        q.Jobs.Single(j => j.Item.Id == "flaky").Status.Should().Be(InstallStatus.Completed);
        q.Jobs.Single(j => j.Item.Id == "flaky").Attempts.Should().Be(2);
        q.Jobs.Single(j => j.Item.Id == "broken").Status.Should().Be(InstallStatus.Failed);
        fake.Calls.Should().NotContain("w.present");
        q.Tracker.Snapshot().Percent.Should().Be(100);
    }

    [Theory]
    [InlineData("vcredist2015x64", "Microsoft Visual C++ v14 Redistributable (x64) - 14.51.36247")]
    [InlineData("vcredist2015x64", "Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.40.33810")]
    [InlineData("vcredist2015x86", "Microsoft Visual C++ v14 Redistributable (x86) - 14.51.36247")]
    [InlineData("java8", "Eclipse Temurin JDK with Hotspot 8u492-b09 (x64)")]
    [InlineData("java8", "Java 8 Update 491 (64-bit)")]
    [InlineData("java17", "Eclipse Temurin JRE with Hotspot 17.0.19+10 (x64)")]
    [InlineData("java21", "Eclipse Temurin JDK with Hotspot 21.0.11+10 (x64)")]
    [InlineData("dotnet8", "Microsoft Windows Desktop Runtime - 8.0.27 (x64)")]
    [InlineData("vcredist2010x64", "Microsoft Visual C++ 2010  x64 Redistributable - 10.0.40219")]
    public void Detects_real_world_display_names(string id, string displayName)
    {
        var c = AppCatalog.Load(Path.Combine(CatalogDir, "apps.json"));
        InstallQueue.IsInstalled(c.Find(id)! with { DetectFile = null }, [displayName]).Should().BeTrue();
    }

    [Theory]
    [InlineData("java17", "Eclipse Temurin JDK with Hotspot 21.0.11+10 (x64)")]
    [InlineData("vcredist2015x86", "Microsoft Visual C++ v14 Redistributable (x64) - 14.51.36247")]
    [InlineData("vcredist2005x86", "Microsoft Visual C++ 2005 Redistributable (x64)")]
    public void Does_not_confuse_versions_or_architectures(string id, string displayName)
    {
        var c = AppCatalog.Load(Path.Combine(CatalogDir, "apps.json"));
        InstallQueue.IsInstalled(c.Find(id)! with { DetectFile = null }, [displayName]).Should().BeFalse();
    }

    [Fact]
    public void Custom_install_location_is_passed_only_where_supported()
    {
        var c = AppCatalog.Load(Path.Combine(CatalogDir, "apps.json"));
        InstallQueue.ArgsFor(c.Find("steam")!, @"D:\Oyunlar").Should().Be("--location \"D:\\Oyunlar\\Steam\"");
        InstallQueue.ArgsFor(c.Find("steam")!, null).Should().BeNull();
        InstallQueue.ArgsFor(c.Find("vcredist2015x64")!, @"D:\Oyunlar").Should().BeNull("runtimes stay on the system drive");
        InstallQueue.ArgsFor(c.Find("xbox")!, @"D:\Oyunlar").Should().BeNull("Store packages cannot be relocated");
        InstallQueue.ArgsFor(c.Find("battlenet")!, @"D:\Oyunlar").Should().Contain("Battle.net").And.NotContain("D:\\Oyunlar");
        InstallQueue.ArgsFor(c.Find("java21")!, @"D:\X").Should().StartWith("--custom");
        InstallQueue.ArgsFor(c.Find("discord")!, @"D:\Oyunlar", @"C:\Apps\Discord").Should().Be(@"--location ""C:\Apps\Discord""", "a per-app folder wins over the root");
        InstallQueue.ArgsFor(c.Find("steam")!, null, @"E:\Steam").Should().Be(@"--location ""E:\Steam""");
        InstallQueue.ArgsFor(c.Find("vcredist2015x64")!, null, @"E:\X").Should().BeNull("runtimes ignore per-app folders too");
    }

    [Fact]
    public async Task Queue_passes_location_to_installer()
    {
        var catalog = new AppCatalog([App("tool") with { Name = "My Tool" }], []);
        var fake = new FakeInstaller();
        var q = new InstallQueue(fake, () => []) { InstallRoot = @"E:\Apps" };
        q.Plan(catalog.Apps, catalog);
        await q.RunAsync(CancellationToken.None);
        fake.Args.Should().ContainSingle().Which.Should().Be("--location \"E:\\Apps\\My Tool\"");
    }

    [Fact]
    public void Detect_file_supports_env_vars_and_wildcards()
    {
        InstallQueue.PathExists(@"%windir%\System32\kernel32.dll").Should().BeTrue();
        InstallQueue.PathExists(@"%windir%\System32\kernel3*.dll").Should().BeTrue();
        InstallQueue.PathExists(@"%windir%\System32\definitely-not-here-*.dll").Should().BeFalse();
    }

    [Fact]
    public void Shipped_catalog_is_consistent()
    {
        var c = AppCatalog.Load(Path.Combine(CatalogDir, "apps.json"));
        c.Apps.Should().HaveCountGreaterThan(40);
        c.Apps.Select(a => a.Id).Should().OnlyHaveUniqueItems();
        c.Bundles.SelectMany(b => b.Items).Should().OnlyContain(id => c.Find(id) != null);
        c.Apps.SelectMany(a => a.DependsOn).Should().OnlyContain(id => c.Find(id) != null);
        foreach (var a in c.Apps.Where(a => a.Detect != null))
        {
            var act = () => System.Text.RegularExpressions.Regex.IsMatch("x", a.Detect!);
            act.Should().NotThrow(a.Id);
        }

        DependencySorter.Sort(c.Apps, c).Should().HaveCount(c.Apps.Count);
    }

    private sealed class FakeInstaller : IPackageInstaller
    {
        private int _flaky;

        public List<string> Calls { get; } = [];

        public List<string?> Args { get; } = [];

        public Task<WingetResult> InstallAsync(string wingetId, string? extraArgs, Action<double, double>? progress, CancellationToken ct)
        {
            Calls.Add(wingetId);
            Args.Add(extraArgs);
            progress?.Invoke(5, 10);
            progress?.Invoke(10, 10);
            var outcome = wingetId switch
            {
                "w.broken" => WingetOutcome.Failed,
                "w.flaky" when _flaky++ == 0 => WingetOutcome.Failed,
                _ => WingetOutcome.Installed,
            };
            return Task.FromResult(new WingetResult(outcome, outcome == WingetOutcome.Failed ? 1603 : 0, "log"));
        }
    }
}

public class ProcessRunnerTests
{
    [Fact]
    public async Task Splits_carriage_return_progress_lines()
    {
        var seen = new List<string>();
        var r = await new SetupPack.Core.Platform.ProcessRunner().RunAsync(
            "powershell", "-NoProfile -Command \"[Console]::Write('10%' + [char]13 + '55%' + [char]13 + '100%' + [char]10 + 'done')\"", seen.Add);
        r.Success.Should().BeTrue();
        seen.Should().Equal("10%", "55%", "100%", "done");
    }
}
