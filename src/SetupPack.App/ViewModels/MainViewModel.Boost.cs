using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Core.Models;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

public partial class BoostRowViewModel(BoostCandidate c) : ObservableObject
{
    public BoostCandidate Candidate { get; } = c;

    public string Name => Candidate.ProcessName + (Candidate.Count > 1 ? $" ×{Candidate.Count}" : string.Empty);

    public string Title => AppHost.ScreenshotMode ? string.Empty : Candidate.Title;

    public string Memory => MainViewModel.FormatMb(Candidate.MemoryBytes / 1048576.0);

    public System.Windows.Media.ImageSource? Icon { get; } = c.Path is null ? null : ExeIcon.Get(c.Path);

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>Game Booster: close picked background apps + High Performance plan, restored on End.</summary>
public partial class MainViewModel
{
    public ObservableCollection<BoostRowViewModel> BoostRows { get; } = [];

    [ObservableProperty]
    private bool _boostActive = Settings.Get("boostPrevPlan") is { Length: > 0 };

    [ObservableProperty]
    private string _boostStatus = string.Empty;

    [ObservableProperty]
    private bool _boostPlan = true;

    [RelayCommand]
    private void RefreshBoost()
    {
        BoostRows.Clear();
        foreach (var c in GameBooster.Candidates())
        {
            BoostRows.Add(new BoostRowViewModel(c));
        }
    }

    [RelayCommand]
    private async Task StartBoostAsync()
    {
        var names = BoostRows.Where(r => r.IsSelected).Select(r => r.Candidate.ProcessName).ToList();
        var r = await new GameBooster(AppHost.Runner).StartAsync(names, BoostPlan);
        Settings.Save("boostPrevPlan", r.PreviousPlan);
        BoostActive = true;
        BoostStatus = Localized.Language == "en"
            ? $"🚀 Boost on: {r.Closed} program(s) closed, ~{FormatMb(r.FreedBytes / 1048576.0)} RAM freed" + (BoostPlan ? ", High Performance plan" : string.Empty)
            : $"🚀 Hızlandırma açık: {r.Closed} program kapatıldı, ~{FormatMb(r.FreedBytes / 1048576.0)} RAM boşaldı" + (BoostPlan ? ", Yüksek Performans planı" : string.Empty);
        Log.Info($"Boost start: closed {r.Closed} failed {r.Failed} freed {r.FreedBytes} prev plan {r.PreviousPlan}");
        RefreshBoost();
    }

    /// <summary>Restores the power plan (also after a crash or restart, from settings).</summary>
    [RelayCommand]
    private async Task EndBoostAsync()
    {
        var prev = Settings.Get("boostPrevPlan") ?? string.Empty;
        await new GameBooster(AppHost.Runner).EndAsync(prev);
        Settings.Save("boostPrevPlan", string.Empty);
        BoostActive = false;
        BoostStatus = Localized.Language == "en" ? "✓ Boost ended, power plan restored." : "✓ Hızlandırma bitti, güç planı geri yüklendi.";
        Log.Info("Boost end, plan restored to " + prev);
    }
}
