using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Core.Models;
using SetupPack.Detection;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

public partial class StartupItemViewModel(StartupEntry entry) : ObservableObject
{
    public StartupEntry Entry { get; } = entry;

    public string Name => Entry.Name;

    public string Source => Entry.Source;

    public string Command => AppHost.ScreenshotMode ? System.IO.Path.GetFileName(Entry.ExePath) : Entry.Command;

    public ImageSource? Icon { get; } = ExeIcon.Get(entry.ExePath);

    public bool NeedsAdmin => Entry.ApprovedKey.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase);

    [ObservableProperty]
    private bool _enabled = entry.Enabled;
}

/// <summary>Start-up programs: toggled through the tweak engine (journaled, revertible).</summary>
public partial class MainViewModel
{
    public ObservableCollection<StartupItemViewModel> StartupItems { get; } = [];

    public int StartupEnabledCount => StartupItems.Count(s => s.Enabled);

    [ObservableProperty]
    private string _startupStatus = string.Empty;

    /// <summary>On/off definitions of every listed entry, so journal entries can be reverted.</summary>
    private IEnumerable<TweakDefinition> StartupTweakDefs => StartupItems.SelectMany(s => new[]
    {
        StartupTweaks.Build(s.Name, s.Entry.ApprovedKey, s.Entry.ApprovedValue, true),
        StartupTweaks.Build(s.Name, s.Entry.ApprovedKey, s.Entry.ApprovedValue, false),
    });

    /// <summary>"Fix" button of a dashboard warning: applies its tweak through the engine (journaled, revertible).</summary>
    [RelayCommand]
    private async Task FixWarningAsync(WarningRow row)
    {
        var t = AllTweaks.FirstOrDefault(x => x.Id == row.FixId);
        if (t is null || !RequireAdmin())
        {
            return;
        }

        var r = await AppHost.CreateEngine().ApplyAsync(t, Machine, "fix-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Log.Info($"Fix {row.FixId}: {r.Outcome} {r.Message}");
        if (r.Outcome is TweakOutcome.Applied or TweakOutcome.AlreadyApplied)
        {
            Warnings.Remove(row);
            _ = RescanAsync();
        }
        else
        {
            System.Windows.MessageBox.Show(r.Message, "SetupPack", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }

        LoadBackups();
    }

    [RelayCommand]
    private void LoadStartup()
    {
        StartupItems.Clear();
        foreach (var e in StartupApps.List())
        {
            StartupItems.Add(new StartupItemViewModel(e));
        }

        OnPropertyChanged(nameof(StartupEnabledCount));
    }

    [RelayCommand]
    private async Task ToggleStartupAsync(StartupItemViewModel item)
    {
        // The switch already flipped Enabled; apply that new state.
        var target = item.Enabled;
        if (item.NeedsAdmin && !RequireAdmin())
        {
            item.Enabled = !target;
            return;
        }

        var t = StartupTweaks.Build(item.Name, item.Entry.ApprovedKey, item.Entry.ApprovedValue, target);
        var r = await AppHost.CreateEngine().ApplyAsync(t, Machine, "startup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        if (r.Outcome is TweakOutcome.Applied or TweakOutcome.AlreadyApplied)
        {
            StartupStatus = (Localized.Language == "en" ? "✓ " + item.Name + (target ? " will start with Windows" : " will no longer start with Windows")
                : "✓ " + item.Name + (target ? " Windows ile başlayacak" : " artık Windows ile başlamayacak"));
            Log.Info($"Startup {item.Name} -> {target}");
        }
        else
        {
            item.Enabled = !target;
            StartupStatus = "✗ " + r.Message;
        }

        OnPropertyChanged(nameof(StartupEnabledCount));
        LoadBackups();
    }
}
