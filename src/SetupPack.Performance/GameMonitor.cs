using System.Collections.Concurrent;
using System.Text.Json;

namespace SetupPack.Performance;

public sealed record GameSession(
    string Game,
    DateTime Start,
    DateTime End,
    FrameStats Stats,
    IReadOnlyList<MetricSample> Samples,
    IReadOnlyList<Finding> Findings)
{
    public TimeSpan Duration => End - Start;

    public string Summary(string lang) => lang == "en"
        ? $"{Game} — {Duration:h\\:mm} — Avg {Stats.AvgFps:0} FPS, 1% low {Stats.Low1Fps:0}." + (Findings.Count > 0 ? " " + Findings[0].En : string.Empty)
        : $"{Game} — {Duration:h\\:mm} — Ort. {Stats.AvgFps:0} FPS, %1 low {Stats.Low1Fps:0}." + (Findings.Count > 0 ? " " + Findings[0].Tr : string.Empty);
}

/// <summary>
/// Detects games from PresentMon traffic (a non-desktop process presenting steadily) and records
/// a session with 1 s metric samples until it stops presenting.
/// </summary>
public sealed class GameMonitor(Func<SessionContext> context, int baseMhz) : IAsyncDisposable
{
    private static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "dwm.exe", "explorer.exe", "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "Discord.exe",
        "SetupPack.exe", "Code.exe", "devenv.exe", "obs64.exe", "Spotify.exe", "steamwebhelper.exe", "EpicGamesLauncher.exe",
        "SearchHost.exe", "StartMenuExperienceHost.exe", "ShellExperienceHost.exe", "TextInputHost.exe", "Teams.exe", "<unknown>",
    };

    private readonly ConcurrentQueue<FrameEvent> _frames = new();
    private PresentMonSession? _pm;
    private CancellationTokenSource? _cts;

    /// <summary>A game was detected (≥ 20 frames/s for 10 s); the argument is its exe name.</summary>
    public event Action<string>? SessionStarted;

    public event Action<GameSession>? SessionEnded;

    public event Action<string, double>? Live;

    public static string SessionsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SetupPack", "sessions");

    public bool Running => _cts is { IsCancellationRequested: false };

    /// <summary>Sampling period; tests shorten it.</summary>
    internal TimeSpan Tick { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>False in tests: sessions are not written to disk.</summary>
    internal bool Persist { get; init; } = true;

    /// <summary>Tests: run the detection loop without PresentMon and feed frames with <see cref="Feed"/>.</summary>
    internal Task? LoopTask { get; private set; }

    internal int Ticks;

    internal void StartDetached()
    {
        _cts = new CancellationTokenSource();
        LoopTask = Task.Run(() => LoopAsync(_cts.Token));
    }

    internal void Feed(FrameEvent e)
    {
        if (!NotGames.Contains(e.Application))
        {
            _frames.Enqueue(e);
        }
    }

    public async Task StartAsync()
    {
        var exe = await PresentMonSession.EnsureDownloadedAsync().ConfigureAwait(false);
        _pm = new PresentMonSession();
        _pm.Frame += e =>
        {
            if (!NotGames.Contains(e.Application))
            {
                _frames.Enqueue(e);
            }
        };
        _pm.Start(exe);
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => LoopAsync(_cts.Token));
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is not null)
        {
            await _cts.CancelAsync().ConfigureAwait(false);
        }

        if (_pm is not null)
        {
            await _pm.DisposeAsync().ConfigureAwait(false);
        }

        _cts?.Dispose();
    }

    public static List<GameSession> LoadSessions()
    {
        if (!Directory.Exists(SessionsDir))
        {
            return [];
        }

        return Directory.GetFiles(SessionsDir, "*.json")
            .Select(f =>
            {
                try
                {
                    return JsonSerializer.Deserialize<GameSession>(File.ReadAllText(f));
                }
                catch (JsonException)
                {
                    return null;
                }
            })
            .OfType<GameSession>()
            .OrderByDescending(s => s.Start)
            .ToList();
    }

    /// <summary>Deletes session files older than <paramref name="days"/> days; returns how many were removed.</summary>
    public static int PruneSessions(int days, string? dir = null)
    {
        dir ??= SessionsDir;
        if (!Directory.Exists(dir))
        {
            return 0;
        }

        var n = 0;
        foreach (var f in new DirectoryInfo(dir).GetFiles("*.json").Where(f => f.LastWriteTime < DateTime.Now.AddDays(-days)))
        {
            try
            {
                f.Delete();
                n++;
            }
            catch (IOException)
            {
            }
        }

        return n;
    }

    public static void Save(GameSession s)
    {
        Directory.CreateDirectory(SessionsDir);
        var name = $"{s.Start:yyyyMMdd-HHmmss}-{string.Concat(s.Game.Where(char.IsLetterOrDigit))}.json";
        File.WriteAllText(Path.Combine(SessionsDir, name), JsonSerializer.Serialize(s));
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        // performance counters can take minutes to open on some PCs: detect games right away and add system metrics once ready
        var samplerTask = Task.Run(() => new SystemSampler(baseMhz), ct);
        SystemSampler? sampler = null;
        try
        {
            await DetectLoopAsync().ConfigureAwait(false);
        }
        finally
        {
            (sampler ?? (samplerTask.IsCompletedSuccessfully ? samplerTask.Result : null))?.Dispose();
        }

        async Task DetectLoopAsync()
        {
            string? game = null;
            var gamePids = new HashSet<int>();
            var start = DateTime.Now;
            var frameTimes = new List<double>();
            var samples = new List<MetricSample>();
            var quietSeconds = 0;
            var candidate = new Dictionary<string, int>();

            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(Tick, ct).ConfigureAwait(false);
                Interlocked.Increment(ref Ticks);
                var batch = new List<FrameEvent>();
                while (_frames.TryDequeue(out var f))
                {
                    batch.Add(f);
                }

                if (game is null)
                {
                    var busiest = batch.GroupBy(b => b.Application).Select(g => (App: g.Key, Count: g.Count())).OrderByDescending(x => x.Count).FirstOrDefault();
                    if (busiest.Count >= 20)
                    {
                        candidate[busiest.App] = candidate.GetValueOrDefault(busiest.App) + 1;
                        if (candidate[busiest.App] >= 10)
                        {
                            game = busiest.App;
                            gamePids = batch.Where(b => b.Application == game).Select(b => b.ProcessId).ToHashSet();
                            start = DateTime.Now;
                            frameTimes.Clear();
                            samples.Clear();
                            candidate.Clear();
                            SessionStarted?.Invoke(game);
                        }
                    }
                    else
                    {
                        candidate.Clear();
                    }

                    continue;
                }

                var mine = batch.Where(b => b.Application == game).Select(b => b.FrameTimeMs).ToList();
                if (mine.Count == 0)
                {
                    if (++quietSeconds >= 10)
                    {
                        Finish(game, start, frameTimes, samples);
                        game = null;
                        quietSeconds = 0;
                    }

                    continue;
                }

                quietSeconds = 0;
                var median = frameTimes.Count > 30 ? frameTimes.Skip(Math.Max(0, frameTimes.Count - 600)).Order().ElementAt(Math.Min(frameTimes.Count, 600) / 2) : mine.Average();
                var stutter = mine.Any(m => m > median * 2);
                frameTimes.AddRange(mine);
                var fps = mine.Count * 1000.0 / Math.Max(1, mine.Sum());
                if (sampler is null && samplerTask.IsCompletedSuccessfully)
                {
                    sampler = samplerTask.Result;
                }

                var seconds = (DateTime.Now - start).TotalSeconds;
                samples.Add(sampler?.Sample(seconds, fps, stutter, gamePids) ?? new MetricSample(seconds, fps, 0, 0, 0, 0, 0, 0, 0, 0, 0, stutter));
                Live?.Invoke(game, fps);
            }
        }
    }

    private void Finish(string game, DateTime start, List<double> frameTimes, List<MetricSample> samples)
    {
        var stats = FrameStats.From(frameTimes);
        var session = new GameSession(Path.GetFileNameWithoutExtension(game), start, DateTime.Now, stats, samples.ToList(), Analyzer.Analyze(samples, stats, context() with { Game = game }));
        if (Persist)
        {
            Save(session);
        }

        SessionEnded?.Invoke(session);
    }
}
