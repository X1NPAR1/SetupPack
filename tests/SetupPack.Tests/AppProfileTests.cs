using FluentAssertions;
using SetupPack.Backup;
using SetupPack.Core.Models;
using SetupPack.Tweaks;

namespace SetupPack.Tests;

public class AppProfileTests
{
    private const string Exe = @"D:\Games\Counter-Strike 2\game\bin\win64\cs2.exe";

    [Fact]
    public void Builds_expected_registry_targets()
    {
        var t = AppProfileTweaks.Build(new AppProfile { ExePath = Exe, RunAsAdmin = true });
        t.Select(x => x.Id).Should().Equal(
            "app:" + Exe.ToLowerInvariant() + ":gpu",
            "app:" + Exe.ToLowerInvariant() + ":compat",
            "app:" + Exe.ToLowerInvariant() + ":priority");
        t[0].Actions[0].Name.Should().Be(Exe);
        t[0].Actions[0].ValueText.Should().Be("GpuPreference=2;");
        t[1].Actions[0].ValueText.Should().Be("~ DISABLEDXMAXIMIZEDWINDOWEDMODE RUNASADMIN");
        t[2].Actions[0].Path.Should().EndWith(@"Image File Execution Options\cs2.exe\PerfOptions");
        t[2].Actions.Select(a => a.Name).Should().Equal("CpuPriorityClass", "IoPriority");
    }

    [Fact]
    public void Optional_qos_and_defender_are_revertible_commands_with_quoted_paths()
    {
        var t = AppProfileTweaks.Build(new AppProfile { ExePath = @"C:\Odd's Games\x.exe", GpuHighPerformance = false, DisableFullscreenOptimizations = false, HighPriority = false, NetworkPriority = true, DefenderExclusion = true });
        t.Should().HaveCount(2).And.OnlyContain(x => x.Actions[0].Revert != null && x.Actions[0].Verify != null);
        t[1].Actions[0].Apply.Should().Contain(@"'C:\Odd''s Games'");
    }

    [Fact]
    public async Task Apply_and_revert_round_trip()
    {
        var reg = new FakeRegistry();
        var db = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.db");
        var tweaks = AppProfileTweaks.Build(new AppProfile { ExePath = Exe, DpiOverride = true });
        using (var j = new ChangeJournal(db))
        {
            var engine = new TweakEngine(j, reg, new FakeServices(), new FakePowercfg());
            foreach (var t in tweaks)
            {
                (await engine.ApplyAsync(t, new MachineContext(22631, true, false), "s")).Outcome.Should().Be(TweakOutcome.Applied);
            }

            reg.Values.Should().HaveCount(4);
            (await engine.RevertAsync(tweaks)).Should().OnlyContain(r => r.Outcome == TweakOutcome.Reverted);
            reg.Values.Should().BeEmpty();
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
    }

    [Fact]
    public void Profiles_persist()
    {
        var f = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.json");
        AppProfileTweaks.Save(f, [new AppProfile { ExePath = Exe, NetworkPriority = true }]);
        AppProfileTweaks.Load(f).Should().ContainSingle().Which.NetworkPriority.Should().BeTrue();
        File.Delete(f);
    }
}
