using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Backup;

namespace SetupPack.App.ViewModels;

public sealed record DriverBackupRow(DriverBackup Backup, string Title, string Info);

/// <summary>Driver exports listed on the Backups page, each restorable with one click (pnputil, admin).</summary>
public partial class MainViewModel
{
    public ObservableCollection<DriverBackupRow> DriverBackups { get; } = [];

    [ObservableProperty]
    private string _driverRestoreStatus = string.Empty;

    private void LoadDriverBackups()
    {
        DriverBackups.Clear();
        foreach (var b in BackupService.ListDriverBackups())
        {
            DriverBackups.Add(new DriverBackupRow(b, b.Created.ToString("dd.MM.yyyy HH:mm"), Loc.F("Db.Info", b.Packages, FormatMb(b.Bytes / 1048576.0))));
        }
    }

    [RelayCommand]
    private static void OpenDriverBackup(DriverBackupRow row) => SetupPack.Tweaks.SystemTools.OpenInExplorer(row.Backup.Path);

    [RelayCommand]
    private async Task RestoreDriversAsync(DriverBackupRow row)
    {
        if (!RequireAdmin()
            || System.Windows.MessageBox.Show(Loc.F("Db.Confirm", row.Title, row.Backup.Packages), "SetupPack",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes)
        {
            return;
        }

        DriverRestoreStatus = Loc.T("Db.Restoring");
        var r = await AppHost.Backup.RestoreDriversAsync(row.Backup.Path);
        DriverRestoreStatus = r.Success ? Loc.T("Db.Restored") : "✗ " + r.Message.Trim();
        Log.Info("Driver restore " + row.Backup.Path + ":\n" + r.Message);
    }
}
