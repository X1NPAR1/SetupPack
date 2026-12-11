using FluentAssertions;
using SetupPack.Detection;
using SetupPack.Tweaks;
using Xunit.Abstractions;

namespace SetupPack.Tests;

public class CrashHistoryTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("0x0000001a (0x0000000000041792, 0xffffa30000001008, 0x0000000000010000, 0x0000000000000000)", 0x1Au)]
    [InlineData("0x00000116 (0xffff9a0c1d2e3460, 0xfffff8066a8e1d44, 0xffffffffc000009a, 0x0000000000000004)", 0x116u)]
    [InlineData("Bilgisayar bir hata denetiminden sonra yeniden başlatıldı. Hata denetimi şuydu: 0x000000d1 (0x0, 0x2, 0x0, 0xfffff80)", 0xD1u)]
    public void Parses_bugcheck_text_in_any_language(string text, uint code)
    {
        var r = CrashHistory.ParseBugCheck(text);
        r.Should().NotBeNull();
        r!.Value.Code.Should().Be(code);
        r.Value.Params.Should().StartWith("0x");
    }

    [Fact]
    public void Garbage_is_not_a_bugcheck() => CrashHistory.ParseBugCheck("no code here").Should().BeNull();

    [Fact]
    public void Known_codes_are_explained_in_both_languages_and_unknown_codes_still_get_a_hint()
    {
        var vt = CrashHistory.Describe(0x116);
        vt.Name.Should().Be("VIDEO_TDR_FAILURE");
        vt.WhatTr.Should().NotBeEmpty();
        vt.CauseEn.Should().Contain("Graphics");
        var unknown = CrashHistory.Describe(0xDEAD);
        unknown.Name.Should().Be("0xDEAD");
        unknown.CauseTr.Should().NotBeEmpty();
        new CrashEvent(DateTime.Now, CrashKind.UnexpectedShutdown, 0, string.Empty, null, PowerButton: true).Info.WhatEn.Should().Contain("power button");
    }

    [Fact]
    public void Reads_real_event_log_without_throwing()
    {
        var list = CrashHistory.Read();
        foreach (var c in list.Take(10))
        {
            output.WriteLine($"{c.Time:s} {c.Kind} {c.CodeHex} {c.Info.Name}");
        }

        list.Should().BeInDescendingOrder(c => c.Time);
    }

    [Fact]
    public async Task Health_check_without_admin_skips_admin_steps_and_reads_disks()
    {
        var items = await new HealthCheck(new SetupPack.Core.Platform.ProcessRunner()).RunAsync(admin: false);
        items.Select(i => i.Id).Should().Equal("disk", "dirty", "dism", "sfc");
        items.Single(i => i.Id == "dism").State.Should().Be(HealthState.Skipped);
        items.Single(i => i.Id == "sfc").State.Should().Be(HealthState.Skipped);
        output.WriteLine(string.Join("\n", items.Select(i => $"{i.Id}: {i.State} {i.Detail}")));
    }

    [Theory]
    [InlineData(0, "No component store corruption detected.\r\nThe operation completed successfully.", HealthState.Ok)]
    [InlineData(0, "The component store is repairable.", HealthState.Warning)]
    [InlineData(1726, "", HealthState.Problem)]
    public void Dism_result(int exit, string text, HealthState state) => HealthCheck.DismState(exit, text).Should().Be(state);
}
