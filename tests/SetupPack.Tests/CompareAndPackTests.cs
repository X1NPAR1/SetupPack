using System.Text.Json;
using FluentAssertions;
using SetupPack.Core.Models;
using SetupPack.Performance;

namespace SetupPack.Tests;

public class CompareAndPackTests
{
    private static GameSession Session(double ft, int stutters, int minutes)
    {
        var start = new DateTime(2026, 1, 1);
        var stats = FrameStats.From(Enumerable.Repeat(ft, 1000).ToList()) with { Stutters = stutters };
        return new GameSession("Game", start, start.AddMinutes(minutes), stats, [], []);
    }

    [Fact]
    public void Compare_computes_percent_changes()
    {
        var before = Session(10, 20, 10);   // 100 fps, 2 stutters/min
        var after = Session(8, 5, 5);       // 125 fps, 1 stutter/min
        var d = SessionCompare.Compare(before, after);
        d.Single(x => x.Key == "avg").ChangePercent.Should().BeApproximately(25, 0.01);
        d.Single(x => x.Key == "avg").Improved.Should().BeTrue();
        d.Single(x => x.Key == "frametime").Improved.Should().BeTrue("lower frame time is better");
        var st = d.Single(x => x.Key == "stutters_per_min");
        st.Before.Should().Be(2);
        st.After.Should().Be(1);
        st.Improved.Should().BeTrue();
        SessionCompare.Summary(d, "en").Should().Be("Average FPS +25.0%, 1% low +25.0%.");
    }

    [Fact]
    public void Pack_round_trip_and_schema_guard()
    {
        var f = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.sppack");
        new PackProfile
        {
            Profile = "performance",
            InstallRoot = @"D:\Games",
            Apps = ["steam", "discord"],
            Tweaks = ["game.dvr"],
            AppProfiles = [JsonSerializer.SerializeToElement(new { ExePath = @"C:\g\x.exe", NetworkPriority = true })],
        }.Save(f);
        var p = PackProfile.Load(f);
        p.Apps.Should().Equal("steam", "discord");
        p.InstallRoot.Should().Be(@"D:\Games");
        p.AppProfiles.Single().GetProperty("NetworkPriority").GetBoolean().Should().BeTrue();

        File.WriteAllText(f, "{\"Schema\":99}");
        ((Action)(() => PackProfile.Load(f))).Should().Throw<InvalidDataException>();
        File.Delete(f);
    }
}
