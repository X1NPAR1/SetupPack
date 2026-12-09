using FluentAssertions;
using SetupPack.Core.Models;
using SetupPack.Installer;

namespace SetupPack.Tests;

public class QueueControlTests
{
    /// <summary>Each install takes ~300 ms and honours cancellation like the real winget process kill.</summary>
    private sealed class SlowInstaller : IPackageInstaller
    {
        public List<string> Started { get; } = [];

        public List<string> Finished { get; } = [];

        public async Task<WingetResult> InstallAsync(string wingetId, string? extraArgs, Action<double, double>? progress, CancellationToken ct)
        {
            lock (Started)
            {
                Started.Add(wingetId);
            }

            for (var i = 1; i <= 10; i++)
            {
                await Task.Delay(30, ct);
                progress?.Invoke(i, 10);
            }

            lock (Finished)
            {
                Finished.Add(wingetId);
            }

            return new WingetResult(WingetOutcome.Installed, 0, string.Empty);
        }
    }

    private static (InstallQueue Q, SlowInstaller I) Make(params string[] ids)
    {
        var catalog = new AppCatalog(ids.Select(i => new AppItem { Id = i, Name = i, Category = "c", WingetId = i }).ToList(), []);
        var inst = new SlowInstaller();
        var q = new InstallQueue(inst, () => []);
        q.Plan(catalog.Apps, catalog);
        return (q, inst);
    }

    private static async Task WaitUntil(Func<bool> cond)
    {
        for (var i = 0; i < 200 && !cond(); i++)
        {
            await Task.Delay(10);
        }

        cond().Should().BeTrue();
    }

    [Fact]
    public async Task Cancel_running_and_queued_items()
    {
        var (q, inst) = Make("a", "b", "c");
        var run = q.RunAsync(CancellationToken.None);
        await WaitUntil(() => q.Current?.Item.Id == "a");
        q.Cancel(q.Jobs.Single(j => j.Item.Id == "c"));
        q.Cancel(q.Current!);
        await run;
        q.Jobs.Select(j => j.Status).Should().Equal(InstallStatus.Cancelled, InstallStatus.Completed, InstallStatus.Cancelled);
        inst.Finished.Should().Equal("b");
    }

    [Fact]
    public async Task Pause_stops_current_and_resume_restarts_it()
    {
        var (q, inst) = Make("a", "b");
        var run = q.RunAsync(CancellationToken.None);
        await WaitUntil(() => q.Current?.Item.Id == "a");
        q.Pause();
        await WaitUntil(() => q.Current is null);
        q.IsPaused.Should().BeTrue();
        q.Jobs[0].Status.Should().Be(InstallStatus.Pending);
        await Task.Delay(150);
        inst.Started.Should().Equal("a"); // nothing new started while paused
        q.Resume();
        await run;
        inst.Finished.Should().Equal("a", "b");
        q.Jobs.Should().OnlyContain(j => j.Status == InstallStatus.Completed);
    }

    [Fact]
    public async Task Move_to_front_runs_next_without_interrupting()
    {
        var (q, inst) = Make("a", "b", "c", "d");
        var run = q.RunAsync(CancellationToken.None);
        await WaitUntil(() => q.Current?.Item.Id == "a");
        q.MoveToFront(q.Jobs.Single(j => j.Item.Id == "d"));
        await run;
        inst.Finished.Should().Equal("a", "d", "b", "c");
        inst.Started.Should().Equal("a", "d", "b", "c");
    }

    [Fact]
    public async Task Start_now_preempts_current_which_resumes_after()
    {
        var (q, inst) = Make("a", "b", "c");
        var run = q.RunAsync(CancellationToken.None);
        await WaitUntil(() => q.Current?.Item.Id == "a");
        q.StartNow(q.Jobs.Single(j => j.Item.Id == "c"));
        await run;
        inst.Finished.Should().Equal("c", "a", "b");
        inst.Started.Should().Equal("a", "c", "a", "b");
    }
}
