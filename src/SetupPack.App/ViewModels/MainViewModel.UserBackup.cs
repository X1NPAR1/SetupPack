using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Backup;

namespace SetupPack.App.ViewModels;

public partial class UserBackupSourceViewModel(BackupSource source) : ObservableObject
{
    public BackupSource Source { get; } = source;

    public string Name => Loc.T("Ub." + Source.Id);

    [ObservableProperty]
    private bool _isSelected = source.Id != "videos" && source.Id != "music";

    [ObservableProperty]
    private string _sizeText = "…";

    public long Bytes { get; set; }
}

/// <summary>Personal files backup card on the Backups page.</summary>
public partial class MainViewModel
{
    private CancellationTokenSource? _userBackupCts;

    public ObservableCollection<UserBackupSourceViewModel> UserBackupSources { get; } = [];

    [ObservableProperty]
    private string _userBackupDest = Settings.Get("userBackupDest") ?? DefaultBackupDrive();

    [ObservableProperty]
    private bool _userBackupBusy;

    [ObservableProperty]
    private double _userBackupPercent;

    [ObservableProperty]
    private string _userBackupStatus = string.Empty;

    /// <summary>A second fixed drive if there is one (a backup on the same disk does not survive a disk failure).</summary>
    private static string DefaultBackupDrive()
    {
        var sys = Path.GetPathRoot(Environment.SystemDirectory);
        var other = DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady && d.DriveType == DriveType.Fixed && !d.Name.Equals(sys, StringComparison.OrdinalIgnoreCase));
        return other?.Name ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Backups");
    }

    private async Task LoadUserBackupSourcesAsync()
    {
        UserBackupSources.Clear();
        foreach (var s in UserDataBackup.DefaultSources())
        {
            UserBackupSources.Add(new UserBackupSourceViewModel(s));
        }

        foreach (var vm in UserBackupSources.ToList())
        {
            var (files, bytes) = await Task.Run(() => UserDataBackup.Measure([vm.Source]));
            vm.Bytes = bytes;
            vm.SizeText = $"{FormatMb(bytes / 1048576.0)} · {files} " + Loc.T("Ub.Files");
        }
    }

    [RelayCommand]
    private void BrowseUserBackup()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Loc.T("Ub.Title") };
        if (Directory.Exists(UserBackupDest))
        {
            dlg.InitialDirectory = UserBackupDest;
        }

        if (dlg.ShowDialog() == true)
        {
            UserBackupDest = dlg.FolderName;
        }
    }

    partial void OnUserBackupDestChanged(string value) => Settings.Save("userBackupDest", value);

    [RelayCommand]
    private async Task RunUserBackupAsync()
    {
        var sources = UserBackupSources.Where(s => s.IsSelected).Select(s => s.Source).ToList();
        var dest = UserBackupDest.Trim();
        if (sources.Count == 0 || !Path.IsPathFullyQualified(dest))
        {
            UserBackupStatus = "✗ " + Loc.T("Ub.Invalid");
            return;
        }

        // never back up into a folder that is itself being backed up
        if (sources.Any(s => Path.GetFullPath(dest).StartsWith(Path.GetFullPath(s.Path), StringComparison.OrdinalIgnoreCase)))
        {
            UserBackupStatus = "✗ " + Loc.T("Ub.Inside");
            return;
        }

        var need = UserBackupSources.Where(s => s.IsSelected).Sum(s => s.Bytes);
        var drive = new DriveInfo(Path.GetPathRoot(dest)!);
        if (drive.IsReady && drive.AvailableFreeSpace < need)
        {
            UserBackupStatus = "✗ " + Loc.F("Ub.NoSpace", FormatMb(need / 1048576.0), FormatMb(drive.AvailableFreeSpace / 1048576.0));
            return;
        }

        _userBackupCts = new CancellationTokenSource();
        UserBackupBusy = true;
        UserBackupPercent = 0;
        try
        {
            var progress = new Progress<UserBackupProgress>(p =>
            {
                UserBackupPercent = p.TotalBytes == 0 ? 100 : p.DoneBytes * 100.0 / p.TotalBytes;
                UserBackupStatus = $"{Loc.Pct(UserBackupPercent)} · {p.Files} " + Loc.T("Ub.Files") + " · " + p.Current;
            });
            var r = await UserDataBackup.RunAsync(sources, dest, progress, _userBackupCts.Token);
            UserBackupStatus = Loc.F("Ub.Done", r.Copied, FormatMb(r.CopiedBytes / 1048576.0), r.Unchanged, r.Failed, r.Destination);
            if (r.Errors.Count > 0)
            {
                Log.Info("User backup errors:\n" + string.Join("\n", r.Errors));
            }
        }
        catch (OperationCanceledException)
        {
            UserBackupStatus = Loc.T("Ub.Cancelled");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            UserBackupStatus = "✗ " + ex.Message;
            Log.Error("User backup failed", ex);
        }
        finally
        {
            UserBackupBusy = false;
            _userBackupCts.Dispose();
            _userBackupCts = null;
        }
    }

    [RelayCommand]
    private void CancelUserBackup() => _userBackupCts?.Cancel();
}
