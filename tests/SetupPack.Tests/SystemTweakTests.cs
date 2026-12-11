using FluentAssertions;
using SetupPack.Core.Abstractions;
using SetupPack.Backup;
using SetupPack.Core.Models;
using SetupPack.Tweaks;

namespace SetupPack.Tests;

public class SystemTweakTests
{
    private const string Ux = @"HKLM\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
    private const string Env = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment";

    private static async Task RoundTrip(FakeRegistry reg, Func<TweakEngine, Task> body)
    {
        var db = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.db");
        using (var j = new ChangeJournal(db))
        {
            await body(new TweakEngine(j, reg, new FakeServices(), new FakePowercfg()));
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
    }

    [Fact]
    public async Task Active_hours_apply_verify_and_revert_to_original()
    {
        var reg = new FakeRegistry();
        reg.Write(Ux, "ActiveHoursStart", 8, RegistryValueKind.DWord);
        reg.Write(Ux, "ActiveHoursEnd", 17, RegistryValueKind.DWord);
        reg.Write(Ux, "SmartActiveHoursState", 1, RegistryValueKind.DWord);
        await RoundTrip(reg, async engine =>
        {
            var r = await engine.ApplyAsync(SystemTweaks.ActiveHours(10, 2), new MachineContext(22631, true, false), "s");
            r.Outcome.Should().Be(TweakOutcome.Applied);
            reg.Read(Ux, "ActiveHoursStart").Value.Should().Be(10);
            reg.Read(Ux, "ActiveHoursEnd").Value.Should().Be(2);
            reg.Read(Ux, "SmartActiveHoursState").Value.Should().Be(0);

            // reverted with the placeholder definition, as the app does
            (await engine.RevertAsync(SystemTweaks.RevertDefinitions().ToList(), SystemTweaks.ActiveHoursId)).Should().OnlyContain(x => x.Outcome == TweakOutcome.Reverted);
            reg.Read(Ux, "ActiveHoursStart").Value.Should().Be(8);
            reg.Read(Ux, "ActiveHoursEnd").Value.Should().Be(17);
            reg.Read(Ux, "SmartActiveHoursState").Value.Should().Be(1);
        });
    }

    [Theory]
    [InlineData(8, 8)]
    [InlineData(0, 20)]
    [InlineData(-1, 5)]
    [InlineData(3, 24)]
    public void Active_hours_rejects_invalid_ranges(int s, int e) =>
        FluentActions.Invoking(() => SystemTweaks.ActiveHours(s, e)).Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    public async Task Java_home_sets_variable_and_path_then_reverts()
    {
        var reg = new FakeRegistry();
        const string OldPath = @"%SystemRoot%\system32;C:\Program Files\Java\jdk8\bin;%JAVA_HOME%\bin";
        reg.Write(Env, "Path", OldPath, RegistryValueKind.ExpandString);
        await RoundTrip(reg, async engine =>
        {
            var t = SystemTweaks.JavaHome(@"C:\Program Files\Eclipse Adoptium\jdk-21\", OldPath);
            (await engine.ApplyAsync(t, new MachineContext(22631, true, false), "s")).Outcome.Should().Be(TweakOutcome.Applied);
            reg.Read(Env, "JAVA_HOME").Value.Should().Be(@"C:\Program Files\Eclipse Adoptium\jdk-21");
            var path = (string)reg.Read(Env, "Path").Value!;
            path.Should().StartWith(@"%JAVA_HOME%\bin;");
            path.Split(';').Count(p => p == @"%JAVA_HOME%\bin").Should().Be(1, "no duplicates");
            reg.Read(Env, "Path").Kind.Should().Be(RegistryValueKind.ExpandString);

            await engine.RevertAsync(SystemTweaks.RevertDefinitions().ToList(), SystemTweaks.JavaHomeId);
            reg.Read(Env, "Path").Value.Should().Be(OldPath);
            reg.Read(Env, "JAVA_HOME").Exists.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData("1.8.0_492", 8)]
    [InlineData("21.0.11", 21)]
    [InlineData("17", 17)]
    public void Java_major_version(string v, int major) => SystemTweaks.MajorVersion(v).Should().Be(major);

    [Fact]
    public void Finds_java_installs_newest_first()
    {
        var root = Path.Combine(Path.GetTempPath(), "sp-java-" + Guid.NewGuid().ToString("N"));
        foreach (var (dir, ver) in new[] { ("jdk-8", "1.8.0_492"), ("jdk-21", "21.0.11"), ("jdk-17", "17.0.19") })
        {
            Directory.CreateDirectory(Path.Combine(root, dir, "bin"));
            File.WriteAllText(Path.Combine(root, dir, "bin", "java.exe"), string.Empty);
            File.WriteAllText(Path.Combine(root, dir, "release"), $"IMPLEMENTOR=\"Eclipse Adoptium\"\nJAVA_VERSION=\"{ver}\"\n");
        }

        Directory.CreateDirectory(Path.Combine(root, "not-java"));
        try
        {
            var found = SystemTweaks.FindJava([root]);
            found.Select(j => SystemTweaks.MajorVersion(j.Version)).Should().Equal(21, 17, 8);
            found[0].Vendor.Should().Be("Eclipse Adoptium");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

/// <summary>Real registry round trip on the CI clean VM (admin): values change, then return exactly to what they were.</summary>
[Trait("Category", "RealSystem")]
public class RealSystemTweakTests
{
    [Fact]
    public async Task Real_active_hours_and_java_home_round_trip()
    {
        if (Environment.GetEnvironmentVariable("SP_REAL_ADMIN") != "1")
        {
            return;
        }

        var reg = new SetupPack.Core.Platform.WindowsRegistry();
        const string Ux = @"HKLM\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
        const string Env = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment";
        var before = new[] { (Ux, "ActiveHoursStart"), (Ux, "ActiveHoursEnd"), (Ux, "SmartActiveHoursState"), (Env, "JAVA_HOME"), (Env, "Path") }
            .Select(x => (x, reg.Read(x.Item1, x.Item2))).ToList();
        var db = Path.Combine(Path.GetTempPath(), $"sp-real-{Guid.NewGuid():N}.db");
        using (var j = new ChangeJournal(db))
        {
            var engine = new TweakEngine(j, reg, new SetupPack.Core.Platform.WindowsServiceController(), new SetupPack.Core.Platform.ProcessRunner());
            var m = new MachineContext(Environment.OSVersion.Version.Build, true, false);
            (await engine.ApplyAsync(SystemTweaks.ActiveHours(9, 1), m, "real")).Outcome.Should().Be(TweakOutcome.Applied);
            SystemTweaks.CurrentActiveHours().Should().Be((9, 1));
            var home = Path.Combine(Path.GetTempPath(), "sp-fake-jdk");
            (await engine.ApplyAsync(SystemTweaks.JavaHome(home, SystemTweaks.MachinePath()), m, "real")).Outcome.Should().Be(TweakOutcome.Applied);
            SystemTweaks.CurrentJavaHome().Should().Be(home);
            SystemTweaks.MachinePath().Should().StartWith(@"%JAVA_HOME%\bin;");
            await engine.RevertAsync(SystemTweaks.RevertDefinitions().ToList());
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
        foreach (var ((key, name), snap) in before)
        {
            var now = reg.Read(key, name);
            now.Exists.Should().Be(snap.Exists, $"{name} existence restored");
            now.Value.Should().BeEquivalentTo(snap.Value, $"{name} value restored");
        }

        SystemTweaks.BroadcastEnvironmentChange();
    }
}

public class DisplayFeatureTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Theory]
    [InlineData(null, "VRROptimizeEnable=1;SwapEffectUpgradeEnable=1;")]
    [InlineData("SwapEffectUpgradeEnable=0;AutoHDREnable=1;", "SwapEffectUpgradeEnable=1;AutoHDREnable=1;VRROptimizeEnable=1;")]
    [InlineData("vrroptimizeenable=0;", "vrroptimizeenable=1;SwapEffectUpgradeEnable=1;")]
    public void Vrr_merges_without_losing_other_settings(string? before, string after) =>
        SystemTweaks.MergeDxSettings(before, ("VRROptimizeEnable", "1"), ("SwapEffectUpgradeEnable", "1")).Should().Be(after);

    [Fact]
    public async Task Vrr_round_trip_restores_other_options()
    {
        const string Dx = @"HKCU\Software\Microsoft\DirectX\UserGpuPreferences";
        var reg = new FakeRegistry();
        reg.Write(Dx, "DirectXUserGlobalSettings", "AutoHDREnable=1;", RegistryValueKind.String);
        var db = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.db");
        using (var j = new ChangeJournal(db))
        {
            var engine = new TweakEngine(j, reg, new FakeServices(), new FakePowercfg());
            (await engine.ApplyAsync(SystemTweaks.Vrr("AutoHDREnable=1;"), new MachineContext(22631, true, false), "s")).Outcome.Should().Be(TweakOutcome.Applied);
            reg.Read(Dx, "DirectXUserGlobalSettings").Value.Should().Be("AutoHDREnable=1;VRROptimizeEnable=1;SwapEffectUpgradeEnable=1;");
            await engine.RevertAsync(SystemTweaks.RevertDefinitions().ToList(), SystemTweaks.VrrId);
            reg.Read(Dx, "DirectXUserGlobalSettings").Value.Should().Be("AutoHDREnable=1;");
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
    }

    [Fact]
    public void Hdr_query_reads_real_monitors()
    {
        var list = SetupPack.Detection.HdrControl.List();
        output.WriteLine("last error: " + SetupPack.Detection.HdrControl.LastError);
        foreach (var d in list)
        {
            output.WriteLine($"{d.Name}: supported={d.Supported} enabled={d.Enabled}");
        }

        if (Environment.GetEnvironmentVariable("CI") is null)
        {
            list.Should().NotBeEmpty("this PC has a monitor attached");
            list.Should().OnlyContain(d => d.Name.Length > 0);
        }
    }
}

public class HdrToggleTests
{
    /// <summary>Opt-in (SP_HDR_TOGGLE=1): switches HDR on a real HDR monitor and back to how it was.</summary>
    [Fact]
    public async Task Real_hdr_toggle_and_restore()
    {
        if (Environment.GetEnvironmentVariable("SP_HDR_TOGGLE") != "1")
        {
            return;
        }

        var d = SetupPack.Detection.HdrControl.List().First(x => x.Supported);
        var original = d.Enabled;
        try
        {
            SetupPack.Detection.HdrControl.Set(d, !original).Should().BeTrue();
            await Task.Delay(3000);
            SetupPack.Detection.HdrControl.List().First(x => x.Name == d.Name).Enabled.Should().Be(!original);
        }
        finally
        {
            SetupPack.Detection.HdrControl.Set(d, original);
            await Task.Delay(3000);
        }

        SetupPack.Detection.HdrControl.List().First(x => x.Name == d.Name).Enabled.Should().Be(original);
    }
}

[Trait("Category", "RealSystem")]
public class RealVrrTests
{
    [Fact]
    public async Task Real_vrr_round_trip_in_hkcu()
    {
        if (Environment.GetEnvironmentVariable("SP_REAL") != "1")
        {
            return;
        }

        var before = SystemTweaks.CurrentDxSettings();
        var db = Path.Combine(Path.GetTempPath(), $"sp-real-{Guid.NewGuid():N}.db");
        using (var j = new ChangeJournal(db))
        {
            var engine = new TweakEngine(j, new SetupPack.Core.Platform.WindowsRegistry(), new FakeServices(), new FakePowercfg());
            (await engine.ApplyAsync(SystemTweaks.Vrr(before), new MachineContext(Environment.OSVersion.Version.Build, true, false), "real")).Outcome
                .Should().BeOneOf(TweakOutcome.Applied, TweakOutcome.AlreadyApplied);
            SystemTweaks.VrrEnabled().Should().BeTrue();
            await engine.RevertAsync(SystemTweaks.RevertDefinitions().ToList(), SystemTweaks.VrrId);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
        SystemTweaks.CurrentDxSettings().Should().Be(before, "the original value (or its absence) is restored");
    }
}
