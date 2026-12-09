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

    public event Action<GameSession>? SessionEnded;

    public event Action<string, double>? Live;

    public static string SessionsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SetupPack", "sessions");

    public bool Running => _cts is { IsCancellationRequested: false };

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
        using var sampler = new SystemSampler(baseMhz);
        string? game = null;
        var gamePids = new HashSet<int>();
        var start = DateTime.Now;
        var frameTimes = new List<double>();
        var samples = new List<MetricSample>();
        var quietSeconds = 0;
        var candidate = new Dictionary<string, int>();

        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(1000, ct).ConfigureAwait(false);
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
            samples.Add(sampler.Sample((DateTime.Now - start).TotalSeconds, fps, stutter, gamePids));
            Live?.Invoke(game, fps);
        }
    }

    private void Finish(string game, DateTime start, List<double> frameTimes, List<MetricSample> samples)
    {
        var stats = FrameStats.From(frameTimes);
        var session = new GameSession(Path.GetFileNameWithoutExtension(game), start, DateTime.Now, stats, samples.ToList(), Analyzer.Analyze(samples, stats, context() with { Game = game }));
        Save(session);
        SessionEnded?.Invoke(session);
    }
}
