using System.Collections.ObjectModel;
using SetupPack.Installer;

namespace SetupPack.App.ViewModels;

/// <summary>Steam-style downloads page: active item, queue, completed and failed lists.</summary>
public partial class MainViewModel
{
    /// <summary>Items of the current (or last) install run, in install order.</summary>
    public ObservableCollection<AppItemViewModel> RunItems { get; } = [];

    public AppItemViewModel? ActiveItem => RunItems.FirstOrDefault(a => a.Status is InstallStatus.Downloading or InstallStatus.Installing);

    public IEnumerable<AppItemViewModel> QueuedItems => RunItems.Where(a => a.Status == InstallStatus.Pending && a != ActiveItem);

    public IEnumerable<AppItemViewModel> CompletedItems => RunItems.Where(a => a.Status is InstallStatus.Completed or InstallStatus.Skipped).Reverse();

    public IEnumerable<AppItemViewModel> FailedItems => RunItems.Where(a => a.Status == InstallStatus.Failed);

    public int QueuedCount => QueuedItems.Count();

    public int CompletedCount => CompletedItems.Count();

    public int FailedCount => FailedItems.Count();

    public bool HasDownloads => RunItems.Count > 0;

    private void PrepareDownloads(IEnumerable<InstallJob> jobs)
    {
        RunItems.Clear();
        foreach (var j in jobs)
        {
            var vm = Apps.FirstOrDefault(a => a.Item.Id == j.Item.Id);
            if (vm is not null && !vm.IsInstalled)
            {
                vm.Status = InstallStatus.Pending;
                vm.Percent = 0;
                vm.Detail = string.Empty;
                RunItems.Add(vm);
            }
        }

        RefreshDownloads();
    }

    private void RefreshDownloads()
    {
        OnPropertyChanged(nameof(ActiveItem));
        OnPropertyChanged(nameof(QueuedItems));
        OnPropertyChanged(nameof(CompletedItems));
        OnPropertyChanged(nameof(FailedItems));
        OnPropertyChanged(nameof(QueuedCount));
        OnPropertyChanged(nameof(CompletedCount));
        OnPropertyChanged(nameof(FailedCount));
        OnPropertyChanged(nameof(HasDownloads));
    }
}
