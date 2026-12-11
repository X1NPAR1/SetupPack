using FluentAssertions;
using SetupPack.Performance;

namespace SetupPack.Tests;

public class GameMonitorEventTests
{
    /// <summary>The start/end events that drive auto boost: a game presenting steadily starts a session, silence ends it.</summary>
    [Fact]
    public async Task Game_start_and_end_events_fire_once_each()
    {
        var started = new List<string>();
        var ended = new TaskCompletionSource<GameSession>();
        await using var m = new GameMonitor(() => new SessionContext(string.Empty, 144, false, false, false, false, 0), 3600)
        {
            Tick = TimeSpan.FromMilliseconds(100),
            Persist = false,
        };
        m.SessionStarted += started.Add;
        m.SessionEnded += s => ended.TrySetResult(s);
        m.StartDetached();

        // ~2.5 s of a game presenting steadily (fed twice per tick so no tick is empty) next to an ignored desktop app
        for (var t = 0; t < 50; t++)
        {
            for (var f = 0; f < 25; f++)
            {
                m.Feed(new FrameEvent("SetupPack.exe", 1, 16.6));
                m.Feed(new FrameEvent("cs2.exe", 4242, 16.6));
            }

            await Task.Delay(50);
        }

        m.LoopTask!.Exception.Should().BeNull();
        m.Ticks.Should().BeGreaterThan(15, $"status {m.LoopTask.Status}");
        started.Should().Equal("cs2.exe");

        // the game stops presenting: the session ends after ~10 quiet ticks
        var finished = await ended.Task.WaitAsync(TimeSpan.FromMinutes(3));
        finished.Game.Should().Be("cs2");
        finished.Stats.AvgFps.Should().BeApproximately(60.2, 1);
        started.Should().HaveCount(1);
    }
}
