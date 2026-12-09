using FluentAssertions;
using Microsoft.Win32;
using SetupPack.Backup;
using SetupPack.Core.Platform;
using SetupPack.Detection;
using SetupPack.Tweaks;

namespace SetupPack.Tests;

public class StartupTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData(new byte[] { 2, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 6, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 3, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 7, 0, 0, 0 }, false)]
    public void Approved_byte_decides_state(byte[]? value, bool enabled) => StartupApps.IsEnabled(value).Should().Be(enabled);

    [Fact]
    public void Command_line_to_exe_path()
    {
        new StartupEntry("d", "\"C:\\Program Files\\Discord\\Update.exe\" --processStart Discord.exe", "s", "k", "a", "d", true).ExePath
            .Should().Be(@"C:\Program Files\Discord\Update.exe");
        new StartupEntry("x", @"C:\Tools\x.exe /min", "s", "k", "a", "x", true).ExePath.Should().Be(@"C:\Tools\x.exe");
    }

    [Fact]
    public async Task Disable_and_revert_with_fake_registry()
    {
        var reg = new FakeRegistry();
        var db = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.db");
        var t = StartupTweaks.Build("Discord", @"HKCU\" + StartupApps.Approved + "Run", "Discord", enable: false);
        using (var j = new ChangeJournal(db))
        {
            var engine = new TweakEngine(j, reg, new FakeServices(), new FakePowercfg());
            (await engine.ApplyAsync(t, new MachineContext(19045, true, false), "s")).Outcome.Should().Be(TweakOutcome.Applied);
            ((byte[])reg.Read(t.Actions[0].Path!, "Discord").Value!)[0].Should().Be(3);
            await engine.RevertAsync([t]);
            reg.Read(t.Actions[0].Path!, "Discord").Exists.Should().BeFalse();
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
    }

    /// <summary>Creates a dummy HKCU Run entry, disables it through the engine, reverts and cleans up.</summary>
    [Fact]
    [Trait("Category", "RealMachine")]
    public async Task Real_hkcu_startup_toggle_round_trip()
    {
        const string name = "SetupPackTestEntry";
        using (var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
        {
            run.SetValue(name, @"C:\SetupPackTest\none.exe");
        }

        var db = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.db");
        try
        {
            var entry = StartupApps.List().Single(e => e.Name == name);
            entry.Enabled.Should().BeTrue();
            var t = StartupTweaks.Build(name, entry.ApprovedKey, entry.ApprovedValue, enable: false);
            using var j = new ChangeJournal(db);
            var engine = new TweakEngine(j, new WindowsRegistry(), new WindowsServiceController(), new ProcessRunner());
            (await engine.ApplyAsync(t, new MachineContext(19045, true, false), "s")).Outcome.Should().Be(TweakOutcome.Applied);
            StartupApps.List().Single(e => e.Name == name).Enabled.Should().BeFalse("Windows/Task Manager would now skip it");
            await engine.RevertAsync([t]);
            StartupApps.List().Single(e => e.Name == name).Enabled.Should().BeTrue();
        }
        finally
        {
            using var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            run.DeleteValue(name, false);
            using var appr = Registry.CurrentUser.CreateSubKey(StartupApps.Approved + "Run");
            appr.DeleteValue(name, false);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(db);
        }
    }
}

public class DisplayTweakTests
{
    private sealed class FakeDisplay(int current, int max) : SetupPack.Core.Abstractions.IDisplay
    {
        public int CurrentHz { get; private set; } = current;

        public int MaxHz => max;

        public bool SetHz(int hz)
        {
            if (hz > max)
            {
                return false;
            }

            CurrentHz = hz;
            return true;
        }
    }

    [Fact]
    public async Task Sets_max_refresh_and_reverts_to_previous()
    {
        var d = new FakeDisplay(60, 165);
        var db = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.db");
        using (var j = new ChangeJournal(db))
        {
            var engine = new TweakEngine(j, new FakeRegistry(), new FakeServices(), new FakePowercfg(), d);
            var t = DisplayTweaks.MaxRefresh();
            (await engine.ApplyAsync(t, new MachineContext(19045, true, false), "s")).Outcome.Should().Be(TweakOutcome.Applied);
            d.CurrentHz.Should().Be(165);
            (await engine.ApplyAsync(t, new MachineContext(19045, true, false), "s")).Outcome.Should().Be(TweakOutcome.AlreadyApplied);
            await engine.RevertAsync([t]);
            d.CurrentHz.Should().Be(60);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
    }

    [Fact]
    public async Task Without_display_the_tweak_fails_cleanly()
    {
        var db = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.db");
        using (var j = new ChangeJournal(db))
        {
            var r = await new TweakEngine(j, new FakeRegistry(), new FakeServices(), new FakePowercfg()).ApplyAsync(DisplayTweaks.MaxRefresh(), new MachineContext(19045, true, false), "s");
            r.Outcome.Should().Be(TweakOutcome.Failed);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
    }
}

public class UnsupportedHardwareTests
{
    private sealed class Runner(string output) : SetupPack.Core.Abstractions.IProcessRunner
    {
        public Task<SetupPack.Core.Abstractions.ProcessResult> RunAsync(string fileName, string arguments, Action<string>? onOutput = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new SetupPack.Core.Abstractions.ProcessResult(0, output, string.Empty));
    }

    [Fact]
    public async Task Hardware_rejected_command_is_incompatible_and_leaves_no_active_journal_entry()
    {
        var t = new SetupPack.Core.Models.TweakDefinition
        {
            Id = "x", Category = "Network", Name = new("x", "x"), Description = new("x", "x"),
            Actions = [new SetupPack.Core.Models.TweakAction { Type = SetupPack.Core.Models.TweakActionType.Command, Apply = "a", Revert = "r", Verify = "v" }],
        };
        var db = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.db");
        using (var j = new ChangeJournal(db))
        {
            var engine = new TweakEngine(j, new FakeRegistry(), new FakeServices(), new Runner("SETUPPACK_UNSUPPORTED"));
            var r = await engine.ApplyAsync(t, new MachineContext(19045, true, false), "s");
            r.Outcome.Should().Be(TweakOutcome.Incompatible);
            j.Active().Should().BeEmpty();
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
    }

    [Fact]
    public async Task Missing_power_setting_is_incompatible()
    {
        var t = new SetupPack.Core.Models.TweakDefinition
        {
            Id = "p", Category = "CPU", Name = new("p", "p"), Description = new("p", "p"),
            Actions = [new SetupPack.Core.Models.TweakAction { Type = SetupPack.Core.Models.TweakActionType.PowerSetting, Subgroup = "SUB_PROCESSOR", Setting = "CPMINCORES", Ac = 100, Dc = 100 }],
        };
        var db = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.db");
        using (var j = new ChangeJournal(db))
        {
            var r = await new TweakEngine(j, new FakeRegistry(), new FakeServices(), new Runner("Invalid Parameters -- try \"/?\" for help")).ApplyAsync(t, new MachineContext(19045, true, false), "s");
            r.Outcome.Should().Be(TweakOutcome.Incompatible);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
    }
}

public class MsixDetectionTests
{
    [Fact]
    [Trait("Category", "RealMachine")]
    public void Store_packages_are_listed_for_detection()
    {
        var names = SetupPack.Detection.InstalledSoftware.List();
        names.Should().Contain(p => p.Publisher == "MSIX", "Store/MSIX apps must be visible to detection");
    }
}
