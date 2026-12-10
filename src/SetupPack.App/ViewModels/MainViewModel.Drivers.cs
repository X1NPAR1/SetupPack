using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Core.Models;
using SetupPack.Installer;

namespace SetupPack.App.ViewModels;

public partial class DriverUpdateViewModel(DriverUpdate update) : ObservableObject
{
    public DriverUpdate Update { get; } = update;

    public string Title => Update.Title;

    public string Info => $"{Update.Manufacturer} · {Update.DriverClass} · {Update.Date} · {MainViewModel.FormatMb(Update.SizeMb)}";

    [ObservableProperty]
    private bool _isSelected = true;
}

public sealed record GpuCard(string Name, string Vendor, string Driver, string Age, string Advice, bool Old);

/// <summary>Drivers page: GPU driver by vendor, devices without drivers, Windows Update driver updates.</summary>
public partial class MainViewModel
{
    private readonly DriverService _drivers = new(AppHost.Runner);

    public ObservableCollection<GpuCard> GpuCards { get; } = [];

    public ObservableCollection<ProblemDevice> ProblemDevices { get; } = [];

    public ObservableCollection<DriverUpdateViewModel> DriverUpdates { get; } = [];

    [ObservableProperty]
    private string _driverStatus = string.Empty;

    [ObservableProperty]
    private bool _driverScanning;

    public string ProblemSummary => ProblemDevices.Count == 0
        ? (Localized.Language == "en" ? "✓ All devices have working drivers." : "✓ Tüm aygıtların sürücüsü çalışıyor.")
        : string.Join("\n", ProblemDevices.Select(d => $"⚠ {d.Name} — {d.Reason(Localized.Language)}"));

    /// <summary>Detects GPUs and pre-selects the vendor's official driver tool when it is not installed.</summary>
    private void LoadGpuDrivers()
    {
        GpuCards.Clear();
        foreach (var g in Report?.Hardware.Gpus ?? [])
        {
            var advice = DriverService.AdviceFor(g.Vendor);
            var app = advice is null ? null : Apps.FirstOrDefault(a => a.Item.Id == advice.AppId);
            if (app is { IsInstalled: false })
            {
                app.IsSelected = true;
            }

            var age = g.DriverAgeDays < 0 ? "?" : Localized.Language == "en" ? $"{g.DriverAgeDays} days old" : $"{g.DriverAgeDays} günlük";
            var text = advice is null ? string.Empty : (Localized.Language == "en" ? advice.En : advice.Tr)
                + (app is { IsInstalled: true } ? (Localized.Language == "en" ? " (already installed)" : " (zaten kurulu)") : string.Empty);
            GpuCards.Add(new GpuCard(g.Name, g.Vendor, g.DriverVersion, age, text, g.DriverAgeDays > 180));
        }
    }

    [RelayCommand]
    private async Task ScanDriversAsync()
    {
        DriverScanning = true;
        DriverStatus = Localized.Language == "en" ? "Scanning devices and Windows Update…" : "Aygıtlar ve Windows Update taranıyor…";
        ProblemDevices.Clear();
        foreach (var d in await Task.Run(DriverService.ProblemDevices))
        {
            ProblemDevices.Add(d);
        }

        OnPropertyChanged(nameof(ProblemSummary));
        DriverUpdates.Clear();
        try
        {
            foreach (var u in await _drivers.SearchWindowsUpdateAsync())
            {
                DriverUpdates.Add(new DriverUpdateViewModel(u));
            }

            DriverStatus = DriverUpdates.Count == 0
                ? (Localized.Language == "en" ? "✓ No driver updates available from Windows Update." : "✓ Windows Update'te bekleyen sürücü güncellemesi yok.")
                : (Localized.Language == "en" ? $"{DriverUpdates.Count} driver update(s) found." : $"{DriverUpdates.Count} sürücü güncellemesi bulundu.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.IO.IOException or UnauthorizedAccessException or System.Management.ManagementException)
        {
            DriverStatus = "✗ " + ex.Message;
        }

        DriverScanning = false;
    }

    [RelayCommand]
    private async Task InstallDriversAsync()
    {
        var ids = DriverUpdates.Where(d => d.IsSelected).Select(d => d.Update.UpdateId).ToList();
        if (ids.Count == 0 || !RequireAdmin())
        {
            return;
        }

        DriverScanning = true;
        DriverStatus = Localized.Language == "en" ? "Downloading and installing drivers…" : "Sürücüler indiriliyor ve kuruluyor…";
        var (installed, reboot, _) = await _drivers.InstallWindowsUpdateAsync(ids);
        NeedsReboot |= reboot;
        DriverStatus = $"✓ {installed}/{ids.Count}" + (reboot ? " · " + Loc.T("Res.Reboot") : string.Empty);
        DriverScanning = false;
        await ScanDriversAsync();
    }

    [RelayCommand]
    private void SelectAllDrivers(string value)
    {
        foreach (var d in DriverUpdates)
        {
            d.IsSelected = value == "true";
        }
    }
}
