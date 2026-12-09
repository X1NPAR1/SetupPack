using FluentAssertions;
using Xunit.Abstractions;
using SetupPack.Core.Models;
using SetupPack.Core.Platform;
using SetupPack.Installer;

namespace SetupPack.Tests;

public class UpgradeTests(ITestOutputHelper output)
{
    private const string En = """
           - \ |
        Name                                                         Id                                     Version        Available       Source
        -----------------------------------------------------------------------------------------------------------------------------------------
        AutoHotkey                                                   AutoHotkey.AutoHotkey                  2.0.26         2.0.33          winget
        Eclipse Temurin JDK with Hotspot 17.0.19+10 (x64)            EclipseAdoptium.Temurin.17.JDK         17.0.19.10     17.0.21.102     winget
        Epic Games Launcher                                          EpicGames.EpicGamesLauncher            1.3.193.0      1.3.210.0       winget
        3 upgrades available.
        """;

    private const string Tr = """
        Ad                         Kimlik                   Sürüm     Kullanılabilir Kaynak
        ----------------------------------------------------------------------------------
        Discord                    Discord.Discord          1.0.9001  1.0.9050       winget
        Mozilla Firefox (x64 tr)   Mozilla.Firefox          120.0     121.0          winget
        2 yükseltme kullanılabilir.
        1 paket, sürüm numaraları belirlenemediği için yükseltmeye dahil edilmedi.
        """;

    [Fact]
    public void Parses_english_table()
    {
        var u = WingetClient.ParseUpgrades(En);
        u.Should().HaveCount(3);
        u[1].Should().Be(new UpgradeItem("Eclipse Temurin JDK with Hotspot 17.0.19+10 (x64)", "EclipseAdoptium.Temurin.17.JDK", "17.0.19.10", "17.0.21.102"));
        u[2].Id.Should().Be("EpicGames.EpicGamesLauncher");
    }

    [Fact]
    public void Parses_turkish_table_and_skips_footer()
    {
        var u = WingetClient.ParseUpgrades(Tr);
        u.Select(x => x.Id).Should().Equal("Discord.Discord", "Mozilla.Firefox");
        u[1].Name.Should().Be("Mozilla Firefox (x64 tr)");
        u[1].Available.Should().Be("121.0");
    }

    [Fact]
    public void Parses_crlf_output_like_a_redirected_process() =>
        WingetClient.ParseUpgrades(En.Replace("\n", "\r\n", StringComparison.Ordinal)).Should().HaveCount(3);

    [Fact]
    public void Empty_or_no_table() => WingetClient.ParseUpgrades("No installed package found.").Should().BeEmpty();

    private sealed class RecordingInstaller : IPackageInstaller
    {
        public List<string> Calls { get; } = [];

        public Task<WingetResult> InstallAsync(string wingetId, string? extraArgs, Action<double, double>? progress, CancellationToken ct)
        {
            Calls.Add("install:" + wingetId);
            return Task.FromResult(new WingetResult(WingetOutcome.Installed, 0, string.Empty));
        }

        public Task<WingetResult> UpgradeAsync(string wingetId, Action<double, double>? progress, CancellationToken ct)
        {
            Calls.Add("upgrade:" + wingetId);
            return Task.FromResult(new WingetResult(WingetOutcome.Installed, 0, string.Empty));
        }

        public Task<WingetResult> UninstallAsync(string wingetId, CancellationToken ct)
        {
            Calls.Add("uninstall:" + wingetId);
            return Task.FromResult(new WingetResult(wingetId == "bad" ? WingetOutcome.Failed : WingetOutcome.Installed, wingetId == "bad" ? 1 : 0, "x"));
        }
    }

    private static AppItem Item(string id) => new() { Id = id, Name = id, Category = "c", WingetId = id, Detect = ".*" };

    [Fact]
    public async Task Upgrades_run_even_though_app_is_installed()
    {
        var inst = new RecordingInstaller();
        var q = new InstallQueue(inst, () => ["anything"]);
        q.PlanOperations([Item("a"), Item("b")], JobKind.Upgrade);
        await q.RunAsync(CancellationToken.None);
        inst.Calls.Should().Equal("upgrade:a", "upgrade:b");
        q.Jobs.Should().OnlyContain(j => j.Status == InstallStatus.Completed);
    }

    [Fact]
    public async Task Uninstall_reports_success_and_failure()
    {
        var inst = new RecordingInstaller();
        var q = new InstallQueue(inst, () => []) { BaseDelay = TimeSpan.Zero };
        q.PlanOperations([Item("ok"), Item("bad")], JobKind.Uninstall);
        await q.RunAsync(CancellationToken.None);
        q.Jobs[0].Status.Should().Be(InstallStatus.Completed);
        q.Jobs[1].Status.Should().Be(InstallStatus.Failed);
    }

    [Fact]
    [Trait("Category", "RealMachine")]
    public async Task Real_winget_upgrade_list()
    {
        var list = await new WingetClient(new ProcessRunner()).ListUpgradesAsync();
        output.WriteLine($"{list.Count} upgrades");
        list.Take(5).ToList().ForEach(u => output.WriteLine($"  {u.Name} | {u.Id} | {u.Version} -> {u.Available}"));
        list.Should().OnlyContain(u => u.Id.Contains('.') || u.Id.Length == 12);
    }
}
