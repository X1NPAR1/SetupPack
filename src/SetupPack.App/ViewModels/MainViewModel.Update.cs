using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Core.Models;
using SetupPack.Installer;

namespace SetupPack.App.ViewModels;

/// <summary>Auto-update from GitHub Releases (SHA256-verified).</summary>
public partial class MainViewModel
{
    private static readonly HttpClient UpdateHttp = new() { Timeout = TimeSpan.FromMinutes(10) };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateButtonText))]
    private UpdateInfo? _updateAvailable;

    [ObservableProperty]
    private string _updateStatus = string.Empty;

    [ObservableProperty]
    private bool _updating;

    [ObservableProperty]
    private bool _autoUpdate = Settings.Get("autoUpdate") != "false";

    partial void OnAutoUpdateChanged(bool value) => Settings.Save("autoUpdate", value ? "true" : "false");

    public string UpdateButtonText => UpdateAvailable is null ? string.Empty
        : Localized.Language == "en" ? $"Update to v{UpdateAvailable.Version}" : $"v{UpdateAvailable.Version} güncellemesi";

    public static Version CurrentVersion => typeof(MainViewModel).Assembly.GetName().Version ?? new Version(1, 0, 0);

    [RelayCommand]
    private async Task CheckUpdatesAsync()
    {
        var en = Localized.Language == "en";
        UpdateStatus = en ? "Checking…" : "Kontrol ediliyor…";
        try
        {
            UpdateAvailable = await new UpdateService(UpdateHttp).CheckAsync(CurrentVersion);
            UpdateStatus = UpdateAvailable is null
                ? (en ? $"✓ You have the latest version (v{Version})." : $"✓ En güncel sürümü kullanıyorsunuz (v{Version}).")
                : (en ? $"New version available: v{UpdateAvailable.Version}" : $"Yeni sürüm mevcut: v{UpdateAvailable.Version}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            UpdateStatus = (en ? "✗ Could not check: " : "✗ Kontrol edilemedi: ") + ex.Message;
        }
    }

    [RelayCommand]
    private async Task InstallUpdateAsync()
    {
        if (UpdateAvailable is null || Updating)
        {
            return;
        }

        var en = Localized.Language == "en";
        if (Progress.IsBusy)
        {
            UpdateStatus = en ? "Finish the current installation first." : "Önce devam eden kurulumun bitmesini bekleyin.";
            return;
        }

        if (System.Windows.MessageBox.Show(
                (en ? $"Download and install SetupPack v{UpdateAvailable.Version}? The app will restart." : $"SetupPack v{UpdateAvailable.Version} indirilip kurulsun mu? Uygulama yeniden başlayacak.")
                + "\n\n" + UpdateAvailable.Notes,
                "SetupPack", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Information) != System.Windows.MessageBoxResult.Yes)
        {
            return;
        }

        Updating = true;
        try
        {
            var progress = new Progress<double>(p => UpdateStatus = (en ? "Downloading update… " : "Güncelleme indiriliyor… ") + Loc.Pct(p));
            var setup = await new UpdateService(UpdateHttp).DownloadAsync(UpdateAvailable, progress);
            UpdateStatus = en ? "✓ Verified (SHA256). Installing…" : "✓ Doğrulandı (SHA256). Kuruluyor…";
            UpdateService.InstallAndRestart(setup);
            App.Current.Shutdown();
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.IO.IOException or TaskCanceledException or System.ComponentModel.Win32Exception)
        {
            UpdateStatus = "✗ " + ex.Message;
        }
        finally
        {
            Updating = false;
        }
    }
}
