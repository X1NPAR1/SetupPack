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
        : "--:--";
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

            TimeSpan? remaining = _speed > 0.001 ? TimeSpan.FromSeconds(Math.Min((total - done) / _speed, 86400)) : null;
            if (total > 0 && done >= total)
            {
                remaining = TimeSpan.Zero;
            }

            return new ProgressSnapshot(total == 0 ? 0 : done * 100 / total, done, total, _speed, remaining, _current, _completed, _items.Count);
        }
    }
}
