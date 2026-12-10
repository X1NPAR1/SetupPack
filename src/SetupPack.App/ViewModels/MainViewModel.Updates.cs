using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Core.Models;
using SetupPack.Detection;
using SetupPack.Installer;

namespace SetupPack.App.ViewModels;

public partial class UpgradeRowViewModel(UpgradeItem u, AppItemViewModel? catalog) : ObservableObject
{
    public UpgradeItem Upgrade { get; } = u;

    public AppItemViewModel? Catalog { get; } = catalog;

    public string Name => Upgrade.Name;

    public string Versions => $"{Upgrade.Version} → {Upgrade.Available}";

    [ObservableProperty]
    private bool _isSelected = true;
}

/// <summary>App updates (winget upgrade) and uninstall, both through the same download queue.</summary>
public partial class MainViewModel
{
    public ObservableCollection<UpgradeRowViewModel> Upgrades { get; } = [];

    [ObservableProperty]
    private bool _upgradesLoading;

    [ObservableProperty]
    private string _upgradesStatus = string.Empty;

    [RelayCommand]
    private async Task LoadUpgradesAsync()
    {
        UpgradesLoading = true;
        UpgradesStatus = Localized.Language == "en" ? "Checking installed apps for updates…" : "Kurulu uygulamalar güncelleme için denetleniyor…";
        try
        {
            var list = await AppHost.Winget.ListUpgradesAsync();
            Upgrades.Clear();
            foreach (var u in list)
            {
                Upgrades.Add(new UpgradeRowViewModel(u, Apps.FirstOrDefault(a => a.Item.WingetId.Equals(u.Id, StringComparison.OrdinalIgnoreCase))));
            }

            UpgradesStatus = Upgrades.Count == 0
                ? (Localized.Language == "en" ? "✓ All apps are up to date." : "✓ Tüm uygulamalar güncel.")
                : (Localized.Language == "en" ? $"{Upgrades.Count} update(s) available." : $"{Upgrades.Count} güncelleme mevcut.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.IO.IOException or UnauthorizedAccessException or System.Net.Http.HttpRequestException)
        {
            UpgradesStatus = "✗ " + ex.Message;
            Log.Error("winget upgrade list failed", ex);
        }
        finally
        {
            UpgradesLoading = false;
        }
    }

    [RelayCommand]
    private Task UpgradeSelectedAsync() => RunOperationsAsync(
        Upgrades.Where(u => u.IsSelected).Select(u => u.Catalog?.Item ?? new AppItem { Id = u.Upgrade.Id, Name = u.Name, Category = "Updates", WingetId = u.Upgrade.Id, SizeMb = 80 }),
        JobKind.Upgrade);

    [RelayCommand]
    private async Task UninstallAppAsync(AppItemViewModel app)
    {
        var en = Localized.Language == "en";
        if (System.Windows.MessageBox.Show(en ? $"Uninstall {app.Name}?" : $"{app.Name} kaldırılsın mı?", "SetupPack",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes)
        {
            return;
        }

        await RunOperationsAsync([app.Item], JobKind.Uninstall);
    }

    /// <summary>Upgrade / uninstall run: same queue, Downloads page, pause/cancel/move-up and history as installs.</summary>
    private async Task RunOperationsAsync(IEnumerable<AppItem> items, JobKind kind)
    {
        var list = items.ToList();
        if (list.Count == 0 || Progress.IsBusy || !RequireAdmin())
        {
            return;
        }

        var tracker = new ProgressTracker();
        var queue = new InstallQueue(Installer, () => []) { Tracker = tracker };
        queue.PlanOperations(list, kind);
        _queue = queue;
        QueuePaused = false;
        queue.QueueChanged += () => App.Current.Dispatcher.Invoke(SyncQueueOrder);
        queue.JobChanged += job => App.Current.Dispatcher.Invoke(() =>
        {
            if (RunItems.FirstOrDefault(a => a.Item.Id == job.Item.Id) is { } vm)
            {
                vm.Status = job.Status;
                vm.Percent = job.ItemPercent;
                vm.Detail = job.Detail;
            }

            RefreshDownloads();
        });

        RunItems.Clear();
        foreach (var j in queue.Jobs)
        {
            var vm = Apps.FirstOrDefault(a => a.Item.Id == j.Item.Id) ?? new AppItemViewModel(j.Item, true);
            vm.Status = InstallStatus.Pending;
            vm.Percent = 0;
            vm.Detail = kind == JobKind.Uninstall ? "Kaldırılacak / To uninstall" : "Güncellenecek / To update";
            RunItems.Add(vm);
        }

        RefreshDownloads();
        Progress.Begin(tracker);
        Progress.Step(1, 1, kind == JobKind.Uninstall ? (Localized.Language == "en" ? "Uninstalling" : "Kaldırılıyor") : (Localized.Language == "en" ? "Updating apps" : "Uygulamalar güncelleniyor"));
        Page = "Downloads";
        try
        {
            await queue.RunAsync(Progress.Cancellation!.Token);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            foreach (var j in queue.Jobs)
            {
                if (kind != JobKind.Uninstall)
                {
                    AddHistory(j);
                }

                Log.Info($"{kind} {j.Item.WingetId}: {j.Status} {j.Detail}");
            }

            Progress.End();
            _queue = null;
            QueuePaused = false;
            LoadHistory();
            RefreshDownloads();
            var installed = await Task.Run(() => InstalledSoftware.List().Select(p => p.Name).ToList());
            foreach (var a in Apps)
            {
                a.IsInstalled = InstallQueue.IsInstalled(a.Item, installed);
            }

            OnPropertyChanged(nameof(MissingCount));
            if (kind == JobKind.Upgrade)
            {
                Bg.Fire(LoadUpgradesAsync(), "LoadUpgradesAsync()");
            }
        }
    }
}
