using System.Diagnostics;
using FluentAssertions;
using SetupPack.Tweaks;

namespace SetupPack.Tests;

public class GameBoosterTests
{
    [Fact]
    public async Task Closes_picked_process_switches_plan_and_restores()
    {
        // a harmless helper process we own
        var victim = Process.Start(new ProcessStartInfo("powershell", "-NoProfile -Command Start-Sleep 60") { CreateNoWindow = true, UseShellExecute = false })!;
        var power = new FakePowercfg { Active = "381b4222-f694-41f0-9685-ff5bb260df2e" };
        var booster = new GameBooster(power);

        // powershell is protected (could be the user's terminal) and must be ignored by name
        var r1 = await booster.StartAsync(["powershell"], highPerformancePlan: false);
        r1.Closed.Should().Be(0);
        victim.HasExited.Should().BeFalse();

        victim.Kill();
        victim.WaitForExit();

        var victim2 = Process.Start(new ProcessStartInfo("ping", "-n 120 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        var r2 = await booster.StartAsync(["PING"], highPerformancePlan: true);
        r2.Closed.Should().BeGreaterThanOrEqualTo(1);
        victim2.HasExited.Should().BeTrue();
        r2.PreviousPlan.Should().Be("381b4222-f694-41f0-9685-ff5bb260df2e");
        power.Active.Should().Be("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

        await booster.EndAsync(r2.PreviousPlan);
        power.Active.Should().Be("381b4222-f694-41f0-9685-ff5bb260df2e");
    }

    [Fact]
    public void System_processes_are_never_candidates()
    {
        var c = GameBooster.Candidates(100);
        c.Should().NotContain(x => GameBooster.IsProtected(x.ProcessName));
        GameBooster.IsProtected("explorer").Should().BeTrue();
        GameBooster.IsProtected("chrome").Should().BeFalse();
        GameBooster.IsProtected("vgc").Should().BeTrue("Vanguard anti-cheat must never be closed");
        GameBooster.IsProtected("EasyAntiCheat").Should().BeTrue();
        GameBooster.IsProtected("steamwebhelper").Should().BeTrue();
    }
}
