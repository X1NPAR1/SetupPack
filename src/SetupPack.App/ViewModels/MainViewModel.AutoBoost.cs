using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

/// <summary>
/// Game-time automation driven by the FPS monitor: boost when a game starts and undo it when the game ends, and empty
/// the standby list when free memory runs low during play.
/// </summary>
public partial class MainViewModel
{
    private const long PurgeThreshold = 1024L << 20;
    private bool _autoBoosted;
    private DateTime _lastPurgeCheck;

    [ObservableProperty]
    private bool _autoBoost = Settings.Get("autoBoost") == "true";

    [ObservableProperty]
    private bool _autoPurge = Settings.Get("autoPurge") == "true";

    [ObservableProperty]
    private string _memoryText = string.Empty;

    [ObservableProperty]
    private string _memoryStatus = string.Empty;

    partial void OnAutoBoostChanged(bool value)
    {
        Settings.Save("autoBoost", value ? "true" : "false");
        if (value)
        {
            // the programs ticked now are the ones closed when a game starts
            Settings.Save("autoBoostApps", string.Join('|', BoostRows.Where(r => r.IsSelected).Select(r => r.Candidate.ProcessName)));
            EnsureMonitoring();
        }
    }

    partial void OnAutoPurgeChanged(bool value)
    {
        Settings.Save("autoPurge", value ? "true" : "false");
        if (value)
        {
            EnsureMonitoring();
        }
    }

    /// <summary>Both automations need the FPS monitor to know when a game is running.</summary>
    private void EnsureMonitoring()
    {
        if (!Monitoring && !AppHost.ScreenshotMode)
        {
            if (!AppHost.IsAdmin)
            {
                MemoryStatus = BoostStatus = Loc.T("Bst.NeedsMonitor");
                return;
            }

            Bg.Fire(ToggleMonitorAsync(), "ToggleMonitorAsync()");
        }
    }

    private async Task OnGameStartedAsync(string game)
    {
        if (!AutoBoost || BoostActive)
        {
            return;
        }

        var names = (Settings.Get("autoBoostApps") ?? string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries);
        var r = await new GameBooster(AppHost.Runner).StartAsync(names, BoostPlan);
        Settings.Save("boostPrevPlan", r.PreviousPlan);
        BoostActive = true;
        _autoBoosted = true;
        BoostStatus = Loc.F("Bst.AutoOn", System.IO.Path.GetFileNameWithoutExtension(game), r.Closed);
        Log.Info($"Auto boost for {game}: closed {r.Closed}, plan {r.PreviousPlan}");
        if (Notifications)
        {
            TrayNotifier.Show("SetupPack", BoostStatus);
        }
    }

    private async Task OnGameEndedAsync()
    {
        if (_autoBoosted)
        {
            _autoBoosted = false;
            await EndBoostAsync();
        }
    }

    /// <summary>Called with every live FPS update; checks memory at most every 5 s.</summary>
    private void OnGameTick()
    {
        if (!AutoPurge || !AppHost.IsAdmin || DateTime.Now - _lastPurgeCheck < TimeSpan.FromSeconds(5))
        {
            return;
        }

        _lastPurgeCheck = DateTime.Now;
        Bg.Fire(Task.Run(() =>
        {
            var before = MemoryTools.Read();
            if (MemoryTools.ShouldPurge(before, PurgeThreshold) && MemoryTools.PurgeStandby())
            {
                var after = MemoryTools.Read();
                var text = Loc.F("Mem.AutoDone", FormatMb(before.FreeBytes / 1048576.0), FormatMb(after.FreeBytes / 1048576.0));
                System.Windows.Application.Current.Dispatcher.Invoke(() => MemoryStatus = $"{DateTime.Now:HH:mm} · {text}");
                Log.Info("Auto standby purge: " + text);
            }
        }), "auto purge");
    }

    [RelayCommand]
    private void RefreshMemory()
    {
        var s = MemoryTools.Read();
        MemoryText = Loc.F("Mem.State", FormatMb(s.FreeBytes / 1048576.0), FormatMb(s.StandbyBytes / 1048576.0), FormatMb(s.TotalBytes / 1048576.0));
    }

    [RelayCommand]
    private async Task PurgeStandbyAsync()
    {
        if (!RequireAdmin())
        {
            return;
        }

        var before = MemoryTools.Read();
        var ok = await Task.Run(MemoryTools.PurgeStandby);
        var after = MemoryTools.Read();
        RefreshMemory();
        MemoryStatus = ok
            ? "✓ " + Loc.F("Mem.Done", FormatMb(Math.Max(0, before.StandbyBytes - after.StandbyBytes) / 1048576.0), FormatMb(before.FreeBytes / 1048576.0), FormatMb(after.FreeBytes / 1048576.0))
            : "✗ " + Loc.T("Mem.Failed");
    }
}
