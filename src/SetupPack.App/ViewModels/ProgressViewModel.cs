using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using SetupPack.Installer;

namespace SetupPack.App.ViewModels;

/// <summary>State for the full-width bottom progress bar: percent, MB, speed, ETA, current item, step.</summary>
public partial class ProgressViewModel : ObservableObject
{
    private readonly DispatcherTimer _timer;
    private ProgressTracker? _tracker;

    public ProgressViewModel()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Refresh();
    }

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private double _percent;

    [ObservableProperty]
    private string _percentText = string.Empty;

    [ObservableProperty]
    private string _sizeText = string.Empty;

    [ObservableProperty]
    private string _speedText = string.Empty;

    [ObservableProperty]
    private string _remainingText = string.Empty;

    [ObservableProperty]
    private string _currentText = Loc.T("Bar.Ready");

    [ObservableProperty]
    private string _stepText = string.Empty;

    [ObservableProperty]
    private string _countText = string.Empty;

    /// <summary>Recent overall speed samples (4/s) for the downloads graph.</summary>
    [ObservableProperty]
    private IReadOnlyList<double> _speedHistory = [];

    [ObservableProperty]
    private string _peakSpeedText = string.Empty;

    public CancellationTokenSource? Cancellation { get; private set; }

    public void Begin(ProgressTracker tracker)
    {
        _tracker = tracker;
        SpeedHistory = [];
        PeakSpeedText = string.Empty;
        Cancellation = new CancellationTokenSource();
        IsBusy = true;
        _timer.Start();
        Refresh();
    }

    public void Step(int index, int total, string text) => StepText = $"{index}/{total} · {text}";

    public void End()
    {
        Refresh();
        _timer.Stop();
        IsBusy = false;
        CurrentText = Loc.T("Bar.Ready");
        Cancellation?.Dispose();
        Cancellation = null;
    }

    public void Cancel() => Cancellation?.Cancel();

    public void Refresh()
    {
        if (_tracker is null)
        {
            return;
        }

        var s = _tracker.Snapshot();
        if (IsBusy)
        {
            var hist = SpeedHistory.ToList();
            hist.Add(s.SpeedMbPerSec);
            SpeedHistory = hist.TakeLast(160).ToList();
            PeakSpeedText = $"{hist.Max():0.0} MB/s";
        }

        Percent = s.Percent;
        PercentText = Loc.Pct(s.Percent);
        SizeText = $"{s.DoneMb:0.0} / {s.TotalMb:0.0} MB";
        SpeedText = s.SpeedMbPerSec > 0.01 ? $"{s.SpeedMbPerSec:0.0} MB/s" : "—";
        var en = Core.Models.Localized.Language == "en";
        RemainingText = _tracker.IsPaused ? (en ? "paused" : "duraklatıldı")
            : s.Remaining is null ? (en ? "calculating…" : "hesaplanıyor…")
            : "~" + s.RemainingText;
        CountText = $"{s.CompletedItems}/{s.TotalItems}";
        if (!string.IsNullOrEmpty(s.CurrentItem))
        {
            CurrentText = s.CurrentItem;
        }
    }
}
