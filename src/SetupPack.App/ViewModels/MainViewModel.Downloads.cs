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

    public IEnumerable<AppItemViewModel> FailedItems => RunItems.Where(a => a.Status is InstallStatus.Failed or InstallStatus.Cancelled);

    public int QueuedCount => QueuedItems.Count();

    public int CompletedCount => CompletedItems.Count();

    public int FailedCount => FailedItems.Count();

    public bool HasDownloads => RunItems.Count > 0;

    private InstallQueue? _queue;

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private bool _queuePaused;

    private InstallJob? JobOf(AppItemViewModel vm) => _queue?.Jobs.FirstOrDefault(j => j.Item.Id == vm.Item.Id);

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void TogglePause()
    {
        if (_queue is null)
        {
            return;
        }

        if (_queue.IsPaused)
        {
            _queue.Resume();
        }
        else
        {
            _queue.Pause();
        }

        QueuePaused = _queue.IsPaused;
        _queue.Tracker.SetPaused(QueuePaused);
        Progress.CurrentText = QueuePaused ? (Core.Models.Localized.Language == "en" ? "Paused" : "Duraklatıldı") : Progress.CurrentText;
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void CancelItem(AppItemViewModel vm)
    {
        if (JobOf(vm) is { } job)
        {
            _queue!.Cancel(job);
        }
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void MoveFront(AppItemViewModel vm)
    {
        if (JobOf(vm) is { } job)
        {
            _queue!.MoveToFront(job);
        }
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void StartNow(AppItemViewModel vm)
    {
        if (JobOf(vm) is { } job)
        {
            if (_queue!.IsPaused)
            {
                _queue.Resume();
                QueuePaused = false;
            }

            _queue.StartNow(job);
        }
    }

    /// <summary>Keeps the visible list in the queue's (possibly re-ordered) order.</summary>
    private void SyncQueueOrder()
    {
        if (_queue is null)
        {
            return;
        }

        var order = _queue.Jobs.Select(j => j.Item.Id).ToList();
        var sorted = RunItems.OrderBy(a => order.IndexOf(a.Item.Id)).ToList();
        for (var i = 0; i < sorted.Count; i++)
        {
            var from = RunItems.IndexOf(sorted[i]);
            if (from != i)
            {
                RunItems.Move(from, i);
            }
        }

        foreach (var j in _queue.Jobs)
        {
            if (RunItems.FirstOrDefault(a => a.Item.Id == j.Item.Id) is { } vm)
            {
                vm.Status = j.Status;
                vm.Detail = j.Detail;
                vm.Percent = j.ItemPercent;
            }
        }

        RefreshDownloads();
    }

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
                vm.Detail = Loc.T("Dl.Queued");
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
