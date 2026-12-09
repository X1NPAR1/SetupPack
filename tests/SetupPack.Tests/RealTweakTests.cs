using FluentAssertions;
using Xunit.Abstractions;
using SetupPack.Backup;
using SetupPack.Core.Models;
using SetupPack.Core.Platform;
using SetupPack.Tweaks;

namespace SetupPack.Tests;

/// <summary>
/// Applies real tweaks on this PC, verifies them, reverts everything and proves with a snapshot diff
/// that the machine is back to its original state. Opt-in: SP_REAL=1. Set SP_REAL_ADMIN=1 (elevated)
/// to include HKLM, service and power tweaks; otherwise only per-user (HKCU) tweaks run.
/// </summary>
[Trait("Category", "RealSystem")]
public class RealTweakTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Apply_verify_revert_leaves_no_diff()
    {
        if (Environment.GetEnvironmentVariable("SP_REAL") != "1")
        {
            return;
        }

        var admin = Environment.GetEnvironmentVariable("SP_REAL_ADMIN") == "1";
        var catalog = TweakCatalog.Load(Path.Combine(InstallerTests.CatalogDir, "tweaks.json"));
        var tweaks = catalog.Tweaks
            .Where(t => !t.Expert && t.Id != "storage.cleanup" && t.Id != "storage.trim")
            .Where(t => admin || t.Actions.All(a => a.Type == TweakActionType.Registry
                && a.Path!.StartsWith("HKCU", StringComparison.OrdinalIgnoreCase)
                && !a.Path.Contains(@"\Policies\", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var registry = new WindowsRegistry();
        var services = new WindowsServiceController();
        var runner = new ProcessRunner();

        // Undo anything a previously interrupted run left behind.
        foreach (var leftover in Directory.GetFiles(Path.GetTempPath(), "sp-real-*.db"))
        {
            using (var j = new ChangeJournal(leftover))
            {
                var undone = await new TweakEngine(j, registry, services, runner).RevertAsync(catalog.Tweaks);
                output.WriteLine($"Leftover {Path.GetFileName(leftover)}: reverted {undone.Count}");
            }

            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(leftover);
        }

        var before = await Snapshot.TakeAsync(tweaks, registry, services, runner);
        var db = Path.Combine(Path.GetTempPath(), $"sp-real-{Guid.NewGuid():N}.db");
        var failures = new List<string>();
        using (var journal = new ChangeJournal(db))
        {
            var engine = new TweakEngine(journal, registry, services, runner);
            var machine = new MachineContext(Environment.OSVersion.Version.Build, true, false);
            try
            {
                foreach (var t in tweaks)
                {
                    var r = await engine.ApplyAsync(t, machine, "real-test");
                    output.WriteLine($"APPLY  {t.Id,-28} {r.Outcome} {r.Message}");
                    if (r.Outcome == TweakOutcome.Failed)
                    {
                        failures.Add($"{t.Id}: {r.Message}");
                    }
                }
            }
            finally
            {
                var reverted = await engine.RevertAsync(catalog.Tweaks);
                output.WriteLine($"REVERT {reverted.Count} actions");
                failures.AddRange(reverted.Where(r => r.Outcome != TweakOutcome.Reverted).Select(r => $"revert {r.Tweak.Id}: {r.Message}"));
            }
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
        failures.Should().BeEmpty();

        var after = await Snapshot.TakeAsync(tweaks, registry, services, runner);
        var diff = before.Where(kv => after[kv.Key] != kv.Value).Select(kv => $"{kv.Key}: {kv.Value} -> {after[kv.Key]}").ToList();
        output.WriteLine($"Tweaks: {tweaks.Count}, checked values: {before.Count}, diff: {diff.Count}");
        diff.ForEach(output.WriteLine);
        diff.Should().BeEmpty();
    }
}

/// <summary>Captures every target a set of tweaks touches.</summary>
public static class Snapshot
{
    public static async Task<Dictionary<string, string>> TakeAsync(
        IEnumerable<TweakDefinition> tweaks, WindowsRegistry registry, WindowsServiceController services, ProcessRunner runner)
    {
        var handlers = new Dictionary<TweakActionType, IActionHandler>
        {
            [TweakActionType.Registry] = new RegistryHandler(registry),
            [TweakActionType.Service] = new ServiceHandler(services),
            [TweakActionType.PowerSetting] = new PowerSettingHandler(runner),
            [TweakActionType.PowerPlan] = new PowerPlanHandler(runner),
            [TweakActionType.Command] = new CommandHandler(runner),
            [TweakActionType.Dns] = new DnsHandler(runner),
        };
        var snap = new Dictionary<string, string>();
        foreach (var t in tweaks)
        {
            for (var i = 0; i < t.Actions.Count; i++)
            {
                var a = t.Actions[i];
                try
                {
                    snap[$"{t.Id}#{i} {handlers[a.Type].Target(a)}"] = await handlers[a.Type].CaptureAsync(a);
                }
                catch (NotSupportedException)
                {
                    snap[$"{t.Id}#{i} {handlers[a.Type].Target(a)}"] = "n/a";
                }
            }
        }

        return snap;
    }
}

[Trait("Category", "RealSystem")]
public class RealAppProfileTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>Per-user app profile options (GPU preference + compatibility flags) applied and reverted on this PC.</summary>
    [Fact]
    public async Task Per_user_app_profile_round_trip()
    {
        if (Environment.GetEnvironmentVariable("SP_REAL") != "1")
        {
            return;
        }

        var reg = new WindowsRegistry();
        var profile = new AppProfile { ExePath = @"C:\SetupPackTest\game.exe", HighPriority = false, DpiOverride = true };
        var tweaks = AppProfileTweaks.Build(profile);
        var before = await Snapshot.TakeAsync(tweaks, reg, new WindowsServiceController(), new ProcessRunner());
        var db = Path.Combine(Path.GetTempPath(), $"sp-real-app-{Guid.NewGuid():N}.db");
        using (var j = new ChangeJournal(db))
        {
            var engine = new TweakEngine(j, reg, new WindowsServiceController(), new ProcessRunner());
            try
            {
                foreach (var t in tweaks)
                {
                    var r = await engine.ApplyAsync(t, new MachineContext(19045, true, false), "real");
                    output.WriteLine($"{t.Id} {r.Outcome}");
                    r.Outcome.Should().Be(TweakOutcome.Applied);
                }
            }
            finally
            {
                await engine.RevertAsync(tweaks);
            }
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(db);
        var after = await Snapshot.TakeAsync(tweaks, reg, new WindowsServiceController(), new ProcessRunner());
        after.Should().BeEquivalentTo(before);
    }
}

[Trait("Category", "RealSystem")]
public class RealRestorePointTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    public async Task Creates_a_restore_point()
    {
        if (Environment.GetEnvironmentVariable("SP_REAL_ADMIN") != "1")
        {
            return;
        }

        // Windows Server (CI runners) has no System Restore; nothing to verify there.
        using (var os = new System.Management.ManagementObjectSearcher("SELECT ProductType FROM Win32_OperatingSystem"))
        {
            if (os.Get().Cast<System.Management.ManagementObject>().Any(o => Convert.ToInt32(o["ProductType"]) != 1))
            {
                output.WriteLine("restore point: skipped (server OS)");
                return;
            }
        }

        var before = SetupPack.Backup.BackupService.ListRestorePoints().Count;
        var r = await new SetupPack.Backup.BackupService(new ProcessRunner(), new WindowsRegistry()).CreateRestorePointAsync("SetupPack test");
        output.WriteLine($"restore point: {r.Success} {r.Message}");
        r.Success.Should().BeTrue(r.Message);
        SetupPack.Backup.BackupService.ListRestorePoints().Count.Should().BeGreaterThan(before);
    }
}
