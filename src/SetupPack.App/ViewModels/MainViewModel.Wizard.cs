using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SetupPack.App.ViewModels;

/// <summary>
/// "I just reinstalled Windows" wizard: 1) essentials are pre-selected (runtimes, GPU driver tool,
/// Windows Update drivers, recommended tweaks) 2) suggested apps 3) summary → one-click run.
/// </summary>
public partial class MainViewModel
{
    [ObservableProperty]
    private bool _wizardOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WizardStepText))]
    private int _wizardStep = 1;

    public string WizardStepText => $"{WizardStep} / 3";

    public int EssentialCount => Apps.Count(a => a.IsSelected && !a.IsInstalled && (a.Item.IsRuntime || a.Item.Category == "GPU"));

    public int ExtraCount => Apps.Count(a => a.IsSelected && !a.IsInstalled && !a.Item.IsRuntime && a.Item.Category != "GPU");

    public int DriverCount => DriverUpdates.Count(d => d.IsSelected);

    [RelayCommand]
    private void OpenFreshWizard()
    {
        // Essentials for a clean Windows: every missing runtime (except legacy XNA) + the GPU vendor tool.
        foreach (var a in Apps.Where(a => !a.IsInstalled))
        {
            a.IsSelected = (a.Item.IsRuntime && a.Item.Id != "xna" && !a.Item.Id.StartsWith("java", StringComparison.Ordinal)) || a.Item.Id == "java21";
        }

        LoadGpuDrivers();
        foreach (var d in DriverUpdates)
        {
            d.IsSelected = true;
        }

        Profile = ProfileOptions.Contains(DefaultProfile) ? DefaultProfile : "balanced";
        WizardStep = 1;
        WizardOpen = true;
        RefreshWizard();
    }

    [RelayCommand]
    private void WizardNext()
    {
        WizardStep = Math.Min(3, WizardStep + 1);
        RefreshWizard();
    }

    [RelayCommand]
    private void WizardBack() => WizardStep = Math.Max(1, WizardStep - 1);

    [RelayCommand]
    private void WizardClose() => WizardOpen = false;

    [RelayCommand]
    private async Task WizardStartAsync()
    {
        WizardOpen = false;
        await RunAsync(install: true, tweaks: true);
    }

    private void RefreshWizard()
    {
        OnPropertyChanged(nameof(EssentialCount));
        OnPropertyChanged(nameof(ExtraCount));
        OnPropertyChanged(nameof(DriverCount));
        SelectionChanged();
    }
}
