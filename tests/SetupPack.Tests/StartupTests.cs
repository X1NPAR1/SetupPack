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
