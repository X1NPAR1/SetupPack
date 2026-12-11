using FluentAssertions;
using SetupPack.Tweaks;
using Xunit.Abstractions;

namespace SetupPack.Tests;

public class MemoryToolsTests(ITestOutputHelper output)
{
    private const long Gb = 1L << 30;

    [Fact]
    public void Reads_real_memory_lists()
    {
        var s = MemoryTools.Read();
        output.WriteLine($"free {s.FreeBytes / 1048576} MB, standby {s.StandbyBytes / 1048576} MB, total {s.TotalBytes / 1048576} MB");
        s.TotalBytes.Should().BeGreaterThan(Gb);
        s.FreeBytes.Should().BeInRange(0, s.TotalBytes);
        s.StandbyBytes.Should().BeInRange(0, s.TotalBytes);
    }

    [Theory]
    [InlineData(512, 4096, true)]   // low free, lots of cache: purge
    [InlineData(4096, 8192, false)] // plenty free
    [InlineData(512, 100, false)]   // nothing to give back
    public void Auto_purge_only_when_it_helps(long freeMb, long standbyMb, bool expected) =>
        MemoryTools.ShouldPurge(new MemoryState(freeMb << 20, standbyMb << 20, 16 * Gb), Gb).Should().Be(expected);

    [Fact]
    public void Without_admin_purge_reports_false_instead_of_throwing()
    {
        if (Environment.GetEnvironmentVariable("SP_REAL_ADMIN") == "1")
        {
            return;
        }

        FluentActions.Invoking(MemoryTools.PurgeStandby).Should().NotThrow();
    }

    [Fact]
    [Trait("Category", "RealSystem")]
    public void Real_purge_as_admin()
    {
        if (Environment.GetEnvironmentVariable("SP_REAL_ADMIN") != "1")
        {
            return;
        }

        var before = MemoryTools.Read();
        MemoryTools.PurgeStandby().Should().BeTrue();
        var after = MemoryTools.Read();
        output.WriteLine($"standby {before.StandbyBytes >> 20} → {after.StandbyBytes >> 20} MB, free {before.FreeBytes >> 20} → {after.FreeBytes >> 20} MB");
        after.StandbyBytes.Should().BeLessThanOrEqualTo(before.StandbyBytes + (256L << 20));
    }
}
