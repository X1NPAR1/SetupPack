namespace SetupPack.Installer;

public sealed record ProgressSnapshot(
    double Percent,
    double DoneMb,
    double TotalMb,
    double SpeedMbPerSec,
    TimeSpan? Remaining,
    string CurrentItem,
    int CompletedItems,
    int TotalItems)
{
    public string RemainingText => Remaining is { } r
        ? r.TotalHours >= 1 ? $"{(int)r.TotalHours}:{r.Minutes:00}:{r.Seconds:00}" : $"{r.Minutes:00}:{r.Seconds:00}"
        : string.Empty;
}

/// <summary>
/// Aggregates weighted work units (MB-equivalents) into an overall percent, speed and ETA.
/// Speed is an exponential moving average so the ETA does not jump around.
/// </summary>
public sealed class ProgressTracker(Func<DateTime>? clock = null)
{
    private readonly Func<DateTime> _clock = clock ?? (() => DateTime.UtcNow);
    private readonly Dictionary<string, (double Weight, double Done)> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();
    private DateTime _lastTick;
    private double _lastDone;
    private double _speed;
    private string _current = string.Empty;
    private int _completed;

    public const double Alpha = 0.3;

    /// <summary>No estimate is shown before this much active time has passed.</summary>
    public static readonly TimeSpan WarmUp = TimeSpan.FromSeconds(3);

    /// <summary>Estimates above this are not shown ("calculating") instead of absurd values.</summary>
    public static readonly TimeSpan MaxEstimate = TimeSpan.FromHours(6);

    private DateTime _start;
    private DateTime? _pausedSince;
    private TimeSpan _pausedTotal;
    private double _gained;
    private double _prevDone;
    private double? _eta;
    private DateTime _etaAt;

    public bool IsPaused => _pausedSince is not null;

    /// <summary>Paused time is excluded from the average rate and the estimate is frozen.</summary>
    public void SetPaused(bool paused)
    {
        lock (_lock)
        {
            var now = _clock();
            if (paused && _pausedSince is null)
            {
                _pausedSince = now;
            }
            else if (!paused && _pausedSince is { } since)
            {
                _pausedTotal += now - since;
                _pausedSince = null;
                _etaAt = now;
            }
        }
    }

    /// <summary>
    /// ETA from the average throughput since the start (total progress gained / active time), not the
    /// instantaneous speed, so install phases with no download traffic don't blow it up. The shown value
    /// counts down between samples and moves only 30 % towards each new raw estimate.
    /// </summary>
    private TimeSpan? EstimateRemaining(double total, double done, DateTime now)
    {
        if (_start == default)
        {
            _start = now;
            _prevDone = done;
            _etaAt = now;
            return null;
        }

        if (done > _prevDone)
        {
            _gained += done - _prevDone;
        }

        _prevDone = done;
        if (_pausedSince is not null)
        {
            return _eta is { } frozen ? TimeSpan.FromSeconds(frozen) : null;
        }

        var active = now - _start - _pausedTotal;
        if (active < WarmUp || _gained <= 0)
        {
            return null;
        }

        var raw = (total - done) / (_gained / active.TotalSeconds);
        var elapsed = (now - _etaAt).TotalSeconds;
        _etaAt = now;
        _eta = _eta is { } prev ? (0.7 * Math.Max(0, prev - elapsed)) + (0.3 * raw) : raw;
        return _eta > MaxEstimate.TotalSeconds ? null : TimeSpan.FromSeconds(Math.Max(0, _eta.Value));
    }

    public void Add(string id, double weightMb)
    {
        lock (_lock)
        {
            _items[id] = (Math.Max(weightMb, 0.1), 0);
        }
    }

    /// <summary>Sets the fraction (0..1) of an item that is done.</summary>
    public void Report(string id, double fraction, string? current = null)
    {
        lock (_lock)
        {
            if (!_items.TryGetValue(id, out var it))
            {
                return;
            }

            var wasDone = it.Done >= it.Weight;
            _items[id] = (it.Weight, Math.Clamp(fraction, 0, 1) * it.Weight);
            if (!wasDone && fraction >= 1)
            {
                _completed++;
            }

            if (current is not null)
            {
                _current = current;
            }
        }
    }

    public ProgressSnapshot Snapshot()
    {
        lock (_lock)
        {
            var total = _items.Values.Sum(v => v.Weight);
            var done = _items.Values.Sum(v => v.Done);
            var now = _clock();
            if (_lastTick == default)
            {
                _lastTick = now;
                _lastDone = done;
            }
            else
            {
                var dt = (now - _lastTick).TotalSeconds;
                if (dt >= 0.25)
                {
                    var instant = Math.Max(0, done - _lastDone) / dt;
                    _speed = _speed == 0 ? instant : (Alpha * instant) + ((1 - Alpha) * _speed);
                    _lastTick = now;
                    _lastDone = done;
                }
            }

            var remaining = EstimateRemaining(total, done, now);
            if (total > 0 && done >= total)
            {
                remaining = TimeSpan.Zero;
            }

            return new ProgressSnapshot(total == 0 ? 0 : done * 100 / total, done, total, _speed, remaining, _current, _completed, _items.Count);
        }
    }
}
