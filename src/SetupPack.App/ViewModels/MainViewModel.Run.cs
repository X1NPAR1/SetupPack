using System.IO;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Core.Models;
using SetupPack.Detection;
using SetupPack.Installer;
using SetupPack.Reporting;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

/// <summary>The one-click pipeline: restore point → registry backup → installs → tweaks → report.</summary>
public partial class MainViewModel
{
    private const double RestoreWeight = 40;
    private const double BackupWeight = 5;
    private const double TweakWeight = 3;
    private const double ReportWeight = 2;

    /// <summary>Installer used by the queue; screenshot mode swaps in a simulator.</summary>
    public IPackageInstaller Installer { get; set; } = new WingetPackageInstaller(AppHost.Winget);

    [RelayCommand]
    private Task RunAllAsync() => RunAsync(install: true, tweaks: true);

    [RelayCommand]
    private Task InstallSelectedAsync() => RunAsync(install: true, tweaks: false);

    [RelayCommand]
    private Task ApplyTweaksAsync() => RunAsync(install: false, tweaks: true);

    [RelayCommand]
    private void CancelRun() => Progress.Cancel();

    /// <summary>Live log shown on the Optimize page while tweaks are applied.</summary>
    public System.Collections.ObjectModel.ObservableCollection<ResultRow> ApplyLog { get; } = [];

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private string _applyStatus = string.Empty;

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private bool _applying;

    public async Task RunAsync(bool install, bool tweaks)
    {
        try
        {
            await RunCoreAsync(install, tweaks);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Never fail silently: show what went wrong and leave the UI usable.
            Log.Error("Run failed", ex);
            Applying = false;
            ApplyStatus = "✗ " + ex.Message;
            if (Progress.IsBusy)
            {
                Progress.End();
            }

            Ui.Error(ex.Message, ex);
        }
    }

    private async Task RunCoreAsync(bool install, bool tweaks)
    {
        if (Progress.IsBusy || !RequireAdmin())
        {
            return;
        }

        if (ConfirmRun && !AppHost.ScreenshotMode && System.Windows.MessageBox.Show(
                Localized.Language == "en"
                    ? $"SetupPack will create a restore point, install {SelectedAppCount} app(s) and apply the selected tweaks.\n\nContinue?"
                    : $"SetupPack bir geri yükleme noktası oluşturacak, {SelectedAppCount} uygulama kuracak ve seçili ayarları uygulayacak.\n\nDevam edilsin mi?",
                "SetupPack", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes)
        {
            return;
        }

        var session = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var apps = install ? Apps.Where(a => a.IsSelected && !a.IsInstalled).ToList() : [];

        // where each app goes: asked every time unless turned off in Settings
        Dictionary<string, string>? locations = null;
        if (apps.Count > 0 && AskLocation && !AppHost.ScreenshotMode)
        {
            var dlg = new LocationDialog(apps.Select(a => a.Item), InstallRoot) { Owner = System.Windows.Application.Current.MainWindow };
            if (dlg.ShowDialog() != true)
            {
                return;
            }

            locations = dlg.Locations;
            AskLocation = dlg.AskNextTime;
        }
        var selectedTweaks = tweaks ? Tweaks.Where(t => t.IsSelected && t.IsCompatible).ToList() : [];
        var tracker = new ProgressTracker();
        var changesSystem = selectedTweaks.Count > 0;
        if (changesSystem)
        {
            tracker.Add("restore", RestoreWeight);
            tracker.Add("backup", BackupWeight);
        }

        var queue = new InstallQueue(Installer, () => InstalledSoftware.List().Select(p => p.Name).ToList())
        {
            Tracker = tracker,
            InstallRoot = string.IsNullOrWhiteSpace(InstallRoot) ? null : InstallRoot,
            Locations = locations,
        };
        queue.Plan(apps.Select(a => a.Item), AppHost.Apps);
        foreach (var t in selectedTweaks)
        {
            tracker.Add("tweak:" + t.Def.Id, TweakWeight);
        }

        tracker.Add("report", ReportWeight);
        Progress.Begin(tracker);
        ApplyLog.Clear();
        Applying = selectedTweaks.Count > 0;
        ApplyStatus = string.Empty;
        _queue = queue;
        QueuePaused = false;
        queue.QueueChanged += () => App.Current.Dispatcher.Invoke(SyncQueueOrder);
        PrepareDownloads(queue.Jobs);
        Page = queue.Jobs.Count > 0 ? "Downloads" : "Optimize";

        var installRows = new List<ResultRow>();
        var tweakRows = new List<ResultRow>();
        var backupRows = new List<ResultRow>();
        var notes = new List<string>();
        var steps = (changesSystem ? 2 : 0) + (apps.Count > 0 || queue.Jobs.Count > 0 ? 1 : 0) + (changesSystem ? 1 : 0) + 1;
        var step = 0;
        var ct = Progress.Cancellation!.Token;
        try
        {
            if (changesSystem)
            {
                // 1. Restore point — nothing changes without it.
                Progress.Step(++step, steps, Loc.T("Step.Restore"));
                ApplyStatus = Loc.T("Step.RestoreLong");
                tracker.Report("restore", 0.05, Loc.T("Step.Restore"));
                var rp = AppHost.ScreenshotMode ? new Backup.BackupResult(true, "OK") : await AppHost.Backup.CreateRestorePointAsync($"SetupPack {session}", ct);
                tracker.Report("restore", 1);
                backupRows.Add(new ResultRow(rp.Success ? "✓" : "✗", Loc.T("Bak.Restore"), rp.Message, string.Empty, string.Empty, "backup"));
                if (!rp.Success)
                {
                    notes.Add(Localized.Language == "en"
                        ? "Restore point could not be created; system changes were cancelled (safety rule)."
                        : "Geri yükleme noktası oluşturulamadı; sistem değişiklikleri iptal edildi (güvenlik kuralı).");
                    selectedTweaks.Clear();
                }

                // 2. Registry export of every key we will touch.
                ApplyLog.Add(new ResultRow(rp.Success ? "✓" : "✗", Loc.T("Bak.Restore"), rp.Message, string.Empty, string.Empty, "backup"));
                Progress.Step(++step, steps, Loc.T("Step.Backup"));
                ApplyStatus = Loc.T("Step.Backup") + "…";
                var keys = selectedTweaks.SelectMany(t => t.Def.Actions).Where(a => a.Type == TweakActionType.Registry).Select(a => a.Path!).ToList();
                var bk = AppHost.ScreenshotMode ? new Backup.BackupResult(true, $"{keys.Count} keys", "…") : await AppHost.Backup.ExportRegistryKeysAsync(keys, session, ct);
                tracker.Report("backup", 1, Loc.T("Step.Backup"));
                backupRows.Add(new ResultRow("✓", ".reg", bk.Path ?? string.Empty, string.Empty, string.Empty, "backup"));
            }

            // 3. Installs
            if (queue.Jobs.Count > 0)
            {
                Progress.Step(++step, steps, Loc.T("Step.Install"));
                queue.JobChanged += job => App.Current.Dispatcher.Invoke(() =>
                {
                    var vm = Apps.FirstOrDefault(a => a.Item.Id == job.Item.Id);
                    if (vm is not null)
                    {
                        vm.Status = job.Status;
                        vm.Percent = job.ItemPercent;
                        vm.Detail = job.Detail;
                    }

                    RefreshDownloads();
                });
                await queue.RunAsync(ct);
                foreach (var j in queue.Jobs)
                {
                    AddHistory(j);
                    var status = j.Status switch { InstallStatus.Completed => "✓", InstallStatus.Skipped or InstallStatus.Cancelled => "↷", _ => "✗" };
                    installRows.Add(new ResultRow(status, j.Item.Name, j.Detail, string.Empty, j.Item.WingetId, "install"));
                    if (j.Status == InstallStatus.Completed)
                    {
                        Apps.First(a => a.Item.Id == j.Item.Id).IsInstalled = true;
                    }

                    NeedsReboot |= j.NeedsReboot;
                }
            }

            // 3b. Windows Update drivers (Microsoft-signed)
            var drivers = install ? DriverUpdates.Where(d => d.IsSelected).ToList() : [];
            if (drivers.Count > 0 && !AppHost.ScreenshotMode)
            {
                tracker.Report("report", 0, Localized.Language == "en" ? "Windows Update drivers" : "Windows Update sürücüleri");
                var (ok, reboot, _) = await _drivers.InstallWindowsUpdateAsync(drivers.Select(d => d.Update.UpdateId), ct);
                NeedsReboot |= reboot;
                installRows.Add(new ResultRow(ok == drivers.Count ? "✓" : "✗", Localized.Language == "en" ? "Drivers (Windows Update)" : "Sürücüler (Windows Update)", $"{ok}/{drivers.Count}", string.Empty, string.Join(", ", drivers.Select(d => d.Update.Model)), "install"));
            }

            // 4. Tweaks
            if (selectedTweaks.Count > 0)
            {
                Progress.Step(++step, steps, Loc.T("Step.Tweaks"));
                ApplyStatus = Loc.T("Step.Tweaks") + "…";
                var engine = AppHost.CreateEngine();
                foreach (var t in selectedTweaks)
                {
                    ct.ThrowIfCancellationRequested();
                    tracker.Report("tweak:" + t.Def.Id, 0.3, t.Name);
                    var r = AppHost.ScreenshotMode
                        ? new TweakResult(t.Def, TweakOutcome.Applied, "OK", [])
                        : await engine.ApplyAsync(t.Def, Machine, session);
                    tracker.Report("tweak:" + t.Def.Id, 1, t.Name);
                    var status = r.Outcome switch
                    {
                        TweakOutcome.Applied => "✓",
                        TweakOutcome.AlreadyApplied => "✓=",
                        TweakOutcome.Incompatible => "↷",
                        _ => "✗",
                    };
                    if (r.Changes.Count == 0)
                    {
                        tweakRows.Add(new ResultRow(status, t.Name, r.Outcome == TweakOutcome.AlreadyApplied ? Loc.T("Opt.Applied") : r.Message, string.Empty, string.Empty, t.Category));
                    }

                    foreach (var c in r.Changes)
                    {
                        tweakRows.Add(new ResultRow(status, t.Name, c.Target, c.Current, c.New, t.Category));
                    }

                    ApplyLog.Add(new ResultRow(status, t.Name, r.Outcome switch
                    {
                        TweakOutcome.Applied => Localized.Language == "en" ? "applied and verified" : "uygulandı ve doğrulandı",
                        TweakOutcome.AlreadyApplied => Loc.T("Opt.Applied"),
                        _ => r.Message,
                    }, string.Empty, string.Empty, t.Category));
                    if (r.Outcome == TweakOutcome.Applied)
                    {
                        t.State = "✓ " + Loc.T("Opt.Applied");
                        NeedsReboot |= t.Def.NeedsReboot;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            notes.Add(Localized.Language == "en" ? "Cancelled by user." : "Kullanıcı tarafından iptal edildi.");
        }

        // 5. Report
        Progress.Step(++step, steps, Loc.T("Step.Report"));
        BuildResults(installRows, tweakRows, backupRows, notes);
        tracker.Report("report", 1, Loc.T("Step.Report"));
        Progress.End();
        Applying = false;
        ApplyStatus = ApplyLog.Count == 0 ? string.Empty
            : (Localized.Language == "en" ? $"✓ Done: {ApplyLog.Count(r => r.Status.StartsWith('✓'))} OK, {ApplyLog.Count(r => r.Status == "✗")} errors. Details are in the report."
                                          : $"✓ Bitti: {ApplyLog.Count(r => r.Status.StartsWith('✓'))} başarılı, {ApplyLog.Count(r => r.Status == "✗")} hata. Ayrıntılar raporda.");
        _queue = null;
        QueuePaused = false;
        LoadHistory();
        RefreshDownloads();
        LoadBackups();
        Page = queue.Jobs.Count > 0 || !tweaks ? "Results" : "Optimize";
    }

    private void BuildResults(List<ResultRow> installs, List<ResultRow> tweaks, List<ResultRow> backups, List<string> notes)
    {
        var en = Localized.Language == "en";
        Results.Clear();
        if (backups.Count > 0)
        {
            Results.Add(new ResultGroup(en ? "Safety backups" : "Güvenlik yedekleri", backups));
        }

        if (installs.Count > 0)
        {
            Results.Add(new ResultGroup(en ? "Installed apps & runtimes" : "Kurulan uygulamalar ve runtime'lar", installs));
        }

        foreach (var g in tweaks.GroupBy(t => t.Kind))
        {
            Results.Add(new ResultGroup(CategoryTitle(g.Key, en), g.ToList()));
        }

        ResultTotals.Clear();
        ResultTotals.Add(new(en ? "Installed" : "Kurulan", installs.Count(r => r.Status == "✓").ToString()));
        ResultTotals.Add(new(en ? "Settings changed" : "Değişen ayar", tweaks.Count(r => r.Status == "✓").ToString()));
        ResultTotals.Add(new(en ? "Skipped" : "Atlanan", (installs.Count(r => r.Status == "↷") + tweaks.Count(r => r.Status is "↷" or "✓=")).ToString()));
        ResultTotals.Add(new(en ? "Errors" : "Hata", (installs.Count(r => r.Status == "✗") + tweaks.Count(r => r.Status == "✗")).ToString()));

        if (NeedsReboot)
        {
            notes.Insert(0, Loc.T("Res.Reboot"));
        }

        notes.Add(en ? "Every change is journaled; use Backups → Revert all to undo." : "Her değişiklik günlüğe yazıldı; geri almak için Yedekler → Tümünü Geri Al.");
        var hw = Report?.Hardware;
        var report = new RunReport(
            en ? "SetupPack result report" : "SetupPack sonuç raporu",
            DateTime.Now,
            [("OS", OsText), ("CPU", CpuText), ("GPU", GpuText), ("RAM", RamText), (en ? "Profile" : "Profil", Profiles.First(p => p.Id == Profile).Name.Text)],
            ResultTotals.Select(t => (t.Key, t.Value)).ToList(),
            Results.Select(g => new ReportSection(g.Title, g.Rows.Select(r => new ReportRow(r.Status, r.Title, r.Detail, r.Before, r.After)).ToList())).ToList(),
            notes);
        try
        {
            ReportPath = HtmlReport.Save(report, AppHost.ReportsDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportPath = HtmlReport.Save(report, Path.GetTempPath());
        }

        ResultNotes.Clear();
        foreach (var n in notes)
        {
            ResultNotes.Add(n);
        }

        HasResults = true;
        _ = hw;
    }

    public System.Collections.ObjectModel.ObservableCollection<string> ResultNotes { get; } = [];

    private static string CategoryTitle(string cat, bool en) => cat switch
    {
        "CPU" => en ? "CPU & power" : "İşlemci ve güç (CPU hızlandırma)",
        "GPU" => en ? "GPU & gaming" : "Ekran kartı ve oyun (GPU hızlandırma)",
        "Network" => en ? "Network" : "Ağ hızlandırma",
        "Privacy" => en ? "Windows extras turned off" : "Kapatılan gereksiz Windows özellikleri",
        "Services" => en ? "Services set to manual" : "Elle başlatmaya alınan servisler",
        "Display" => en ? "Display & input" : "Ekran ve giriş",
        "Visual" => en ? "Visual effects" : "Görsel efektler",
        "Storage" => en ? "Storage" : "Depolama",
        "Update" => en ? "Windows Update" : "Windows Update",
        "Expert" => en ? "Expert" : "Uzman",
        _ => cat,
    };
}
