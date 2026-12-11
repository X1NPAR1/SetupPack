using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Backup;
using SetupPack.Core.Models;
using SetupPack.Detection;
using SetupPack.Installer;
using SetupPack.Performance;
using SetupPack.Reporting;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    public MainViewModel()
    {
        Bundles = new(AppHost.Apps.Bundles.Select(b => new BundleViewModel(b)));
        Profiles = AppHost.Tweaks.Profiles;
    }

    public ProgressViewModel Progress { get; } = new();

    public Loc L => Loc.I;

    public bool IsAdmin => AppHost.IsAdmin || AppHost.ScreenshotMode;

    public string Version => typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    // ---------- navigation ----------
    [ObservableProperty]
    private string _page = "Dashboard";

    [RelayCommand]
    private void Navigate(string page) => Page = page;

    // ---------- system ----------
    [ObservableProperty]
    private SystemReport? _report;

    [ObservableProperty]
    private bool _loading = true;

    public ObservableCollection<KeyValueRow> SystemRows { get; } = [];

    public ObservableCollection<WarningRow> Warnings { get; } = [];

    public MachineContext Machine => Report is null
        ? new MachineContext(Environment.OSVersion.Version.Build, true, false)
        : new MachineContext(Report.Os.Build, Report.Os.HasGroupPolicyEditor, Report.Hardware.IsLaptop);

    public string OsText => Report is null ? "…" : $"{Report.Os.Name} {Report.Os.DisplayVersion} (Build {Report.Os.FullBuild})";

    public string CpuText => Report?.Hardware.Cpu.Name ?? "…";

    public string GpuText => Report is null ? "…" : string.Join(", ", Report.Hardware.Gpus.Select(g => g.Name));

    public string RamText => Report is null ? "…" : $"{Report.Hardware.Ram.TotalBytes / 1073741824.0:0} GB · {Report.Hardware.Ram.ConfiguredSpeedMhz} MHz";

    public int HealthScore => Report?.HealthScore ?? 0;

    // ---------- apps ----------
    public ObservableCollection<AppItemViewModel> Apps { get; } = [];

    public ObservableCollection<AppItemViewModel> Runtimes { get; } = [];

    public ObservableCollection<BundleViewModel> Bundles { get; }

    [ObservableProperty]
    private string _search = string.Empty;

    public IEnumerable<IGrouping<string, AppItemViewModel>> CatalogGroups =>
        Apps.Where(a => !a.Item.IsRuntime && !a.Item.Popular && (Search.Length == 0 || a.Name.Contains(Search, StringComparison.OrdinalIgnoreCase)))
            .GroupBy(a => a.Category);

    public IEnumerable<AppItemViewModel> PopularApps =>
        Apps.Where(a => a.Item.Popular && (Search.Length == 0 || a.Name.Contains(Search, StringComparison.OrdinalIgnoreCase)));

    public int MissingCount => Runtimes.Count(r => !r.IsInstalled);

    public int SelectedAppCount => Apps.Count(a => a.IsSelected && !a.IsInstalled);

    private IEnumerable<AppItemViewModel> ToInstall => Apps.Where(a => a.IsSelected && !a.IsInstalled);

    public string DownloadText => FormatMb(ToInstall.Sum(a => a.Item.SizeMb));

    public string DiskText => FormatMb(ToInstall.Sum(a => a.Item.EstimatedDiskMb));

    // ---------- install location ----------
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallRootText), nameof(FreeText), nameof(TargetDrive), nameof(NotEnoughSpace))]
    private string? _installRoot = Settings.Get("installRoot");

    public string InstallRootText => string.IsNullOrWhiteSpace(InstallRoot)
        ? (Localized.Language == "en" ? "Default (Program Files)" : "Varsayılan (Program Files)")
        : InstallRoot!;

    public string TargetDrive => (Path.GetPathRoot(string.IsNullOrWhiteSpace(InstallRoot) ? Environment.SystemDirectory : InstallRoot) ?? "C:\\").TrimEnd('\\');

    [RelayCommand]
    private void BrowseInstallRoot()
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = Localized.Language == "en" ? "Where should apps be installed?" : "Uygulamalar nereye kurulsun?",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            SelectedPath = InstallRoot ?? string.Empty,
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            InstallRoot = dlg.SelectedPath;
            Settings.Save("installRoot", InstallRoot);
        }
    }

    [RelayCommand]
    private void ResetInstallRoot()
    {
        InstallRoot = null;
        Settings.Save("installRoot", string.Empty);
    }

    private double FreeMbOn(string drive)
    {
        try
        {
            return new DriveInfo(drive).AvailableFreeSpace / 1048576.0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException)
        {
            return 0;
        }
    }

    public string FreeText => $"{TargetDrive} {FormatMb(FreeMbOn(TargetDrive))}";

    public bool NotEnoughSpace => FreeMbOn(TargetDrive) < ToInstall.Sum(a => a.Item.EstimatedDiskMb) + 2048;

    public static string FormatMb(double mb) => mb >= 1024 ? $"{mb / 1024:0.0} GB" : $"{mb:0} MB";

    private void SelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedAppCount));
        OnPropertyChanged(nameof(DownloadText));
        OnPropertyChanged(nameof(DiskText));
        OnPropertyChanged(nameof(NotEnoughSpace));
    }

    /// <summary>Selects every not-installed app in a group: "runtimes", "popular", "all" or a category name.</summary>
    [RelayCommand]
    private void SelectAll(string group)
    {
        foreach (var a in GroupItems(group).Where(a => !a.IsInstalled))
        {
            a.IsSelected = true;
        }

        SelectionChanged();
    }

    [RelayCommand]
    private void ClearAll(string group)
    {
        foreach (var a in GroupItems(group))
        {
            a.IsSelected = false;
        }

        SelectionChanged();
    }

    private IEnumerable<AppItemViewModel> GroupItems(string group) => group switch
    {
        "all" => Apps,
        "runtimes" => Runtimes,
        "popular" => Apps.Where(a => a.Item.Popular),
        _ => Apps.Where(a => a.Category == group && !a.Item.Popular && !a.Item.IsRuntime),
    };

    partial void OnSearchChanged(string value)
    {
        OnPropertyChanged(nameof(CatalogGroups));
        OnPropertyChanged(nameof(PopularApps));
    }

    [RelayCommand]
    private void SelectBundle(BundleViewModel b)
    {
        foreach (var a in Apps)
        {
            if (b.Bundle.Items.Contains(a.Item.Id) && !a.IsInstalled)
            {
                a.IsSelected = true;
            }
        }

        OnPropertyChanged(nameof(SelectedAppCount));
    }

    // ---------- tweaks ----------
    public IReadOnlyList<TweakProfile> Profiles { get; }

    public ObservableCollection<TweakViewModel> Tweaks { get; } = [];

    public ObservableCollection<PreviewRow> Preview { get; } = [];

    [ObservableProperty]
    private string _profile = "balanced";

    [ObservableProperty]
    private bool _expert;

    public IEnumerable<IGrouping<string, TweakViewModel>> TweakGroups => Tweaks.Where(t => Expert || !t.Def.Expert).GroupBy(t => t.Category);

    public int SelectedTweakCount => Tweaks.Count(t => t.IsSelected && t.IsCompatible);

    partial void OnProfileChanged(string value) => ApplyProfileSelection();

    partial void OnExpertChanged(bool value)
    {
        ApplyProfileSelection();
        OnPropertyChanged(nameof(TweakGroups));
    }

    private void ApplyProfileSelection()
    {
        foreach (var t in Tweaks)
        {
            t.IsSelected = t.IsCompatible && t.Def.Profiles.Contains(Profile) && (Expert || !t.Def.Expert);
        }

        OnPropertyChanged(nameof(SelectedTweakCount));
    }

    [RelayCommand]
    private void SetProfile(string id) => Profile = id;

    [RelayCommand]
    private async Task PreviewTweaksAsync()
    {
        Preview.Clear();
        var engine = AppHost.CreateEngine();
        foreach (var t in Tweaks.Where(t => t.IsSelected))
        {
            foreach (var line in (await engine.PreviewAsync(t.Def)).Where(l => !l.AlreadyApplied))
            {
                Preview.Add(new PreviewRow(t.Name, line.Target, line.Current, line.New, line.AlreadyApplied));
            }
        }
    }

    // ---------- performance ----------
    public ObservableCollection<SessionViewModel> Sessions { get; } = [];

    [ObservableProperty]
    private SessionViewModel? _selectedSession;

    [ObservableProperty]
    private bool _monitoring;

    [ObservableProperty]
    private string _liveText = string.Empty;

    private GameMonitor? _monitor;

    [RelayCommand]
    private async Task ToggleMonitorAsync()
    {
        if (_monitor is not null)
        {
            await _monitor.DisposeAsync();
            _monitor = null;
            Monitoring = false;
            await OnGameEndedAsync();
            LiveText = string.Empty;
            return;
        }

        var hw = Report?.Hardware;
        _monitor = new GameMonitor(
            () => new SessionContext(string.Empty, hw?.Displays.FirstOrDefault()?.CurrentHz ?? 60, hw?.OnBattery ?? false, false, false, hw?.Ram.LikelyXmpOff ?? false, hw?.Gpus.FirstOrDefault()?.DriverAgeDays ?? 0),
            hw?.Cpu.MaxClockMhz ?? 3000);
        _monitor.Live += (game, fps) => Application.Current.Dispatcher.Invoke(() =>
        {
            LiveText = $"● {game}: {fps:0} FPS";
            OnGameTick();
        });
        _monitor.SessionStarted += game => Application.Current.Dispatcher.Invoke(() => Bg.Fire(OnGameStartedAsync(game), "OnGameStartedAsync()"));
        _monitor.SessionEnded += s => Application.Current.Dispatcher.Invoke(() =>
        {
            Bg.Fire(OnGameEndedAsync(), "OnGameEndedAsync()");
            var vm = new SessionViewModel(s);
            Sessions.Insert(0, vm);
            SelectedSession = vm;
            if (Notifications)
            {
                TrayNotifier.Show("SetupPack", s.Summary(Localized.Language));
            }
        });
        try
        {
            await _monitor.StartAsync();
            Monitoring = true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Net.Http.HttpRequestException or System.ComponentModel.Win32Exception)
        {
            _monitor = null;
            Ui.Error(ex.Message, ex);
        }
    }

    // ---------- backups ----------
    public ObservableCollection<JournalRow> Journal { get; } = [];

    public ObservableCollection<KeyValueRow> RestorePoints { get; } = [];

    [ObservableProperty]
    private JournalRow? _selectedJournal;

    [ObservableProperty]
    private string _backupMessage = string.Empty;

    [RelayCommand]
    private async Task CreateRestorePointAsync()
    {
        if (!RequireAdmin())
        {
            return;
        }

        BackupMessage = Loc.T("Step.Restore") + "…";
        var r = await AppHost.Backup.CreateRestorePointAsync("SetupPack manual");
        BackupMessage = r.Success ? "✓ OK" : "✗ " + r.Message;
        LoadBackups();
    }

    [RelayCommand]
    private async Task RevertAllAsync()
    {
        if (!RequireAdmin())
        {
            return;
        }

        var results = await AppHost.CreateEngine().RevertAsync(AllTweaks);
        BackupMessage = Loc.F("Bak.RevertedN", results.Count(r => r.Outcome == TweakOutcome.Reverted), results.Count);
        LoadBackups();
        await RefreshTweakStateAsync();
    }

    [RelayCommand]
    private async Task RevertSelectedAsync()
    {
        if (SelectedJournal is null || !RequireAdmin())
        {
            return;
        }

        var results = await AppHost.CreateEngine().RevertAsync(AllTweaks, SelectedJournal.TweakId);
        BackupMessage = Loc.F("Bak.RevertedN", results.Count(r => r.Outcome == TweakOutcome.Reverted), results.Count);
        LoadBackups();
    }

    [RelayCommand]
    private async Task ExportDriversAsync()
    {
        if (!RequireAdmin())
        {
            return;
        }

        BackupMessage = "…";
        DriverRestoreStatus = Loc.T("Db.Exporting");
        var r = await AppHost.Backup.ExportDriversAsync(DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        BackupMessage = (r.Success ? "✓ " : "✗ ") + r.Path;
        DriverRestoreStatus = string.Empty;
        LoadDriverBackups();
    }

    [RelayCommand]
    private async Task ExportAppListAsync()
    {
        BackupMessage = "…";
        var r = await AppHost.Backup.ExportAppListAsync(DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        BackupMessage = (r.Success ? "✓ " : "✗ ") + r.Path;
    }

    public void LoadBackups()
    {
        Journal.Clear();
        var all = AllTweaks;
        foreach (var e in AppHost.Journal.All().Take(300))
        {
            var t = all.FirstOrDefault(x => x.Id == e.TweakId);
            Journal.Add(new JournalRow(e.Id, e.AppliedAt.ToString("dd.MM HH:mm"), t?.Name.Text ?? e.TweakId, e.Target, Short(e.PreviousState), e.NewState, e.Reverted, e.TweakId));
        }

        LoadDriverBackups();
        RestorePoints.Clear();
        foreach (var (seq, desc, created) in BackupService.ListRestorePoints())
        {
            RestorePoints.Add(new KeyValueRow(created.ToString("dd.MM.yyyy HH:mm"), $"#{seq} {desc}"));
        }
    }

    private static string Short(string s) => s.Length > 60 ? s[..57] + "…" : s;

    // ---------- results ----------
    public ObservableCollection<ResultGroup> Results { get; } = [];

    public ObservableCollection<KeyValueRow> ResultTotals { get; } = [];

    [ObservableProperty]
    private string? _reportPath;

    [ObservableProperty]
    private bool _needsReboot;

    [ObservableProperty]
    private bool _hasResults;

    [RelayCommand]
    private void OpenReport()
    {
        if (ReportPath is not null)
        {
            Process.Start(new ProcessStartInfo(ReportPath) { UseShellExecute = true });
        }
    }

    [RelayCommand]
    private static void RebootNow() => Process.Start(new ProcessStartInfo("shutdown", "/r /t 30 /c \"SetupPack\"") { UseShellExecute = false, CreateNoWindow = true });

    // ---------- settings ----------
    [RelayCommand]
    private void SetLanguage(string lang)
    {
        Loc.I.SetLanguage(lang);
        Settings.Save("lang", lang);
        foreach (var p in GetType().GetProperties().Where(p => p.Name.EndsWith("Text", StringComparison.Ordinal) || p.Name.EndsWith("Groups", StringComparison.Ordinal)))
        {
            OnPropertyChanged(p.Name);
        }

        var tweaks = Tweaks.ToList();
        Tweaks.Clear();
        foreach (var t in tweaks)
        {
            var copy = new TweakViewModel(t.Def, t.Incompatible) { IsSelected = t.IsSelected, State = t.State };
            Tweaks.Add(copy);
        }

        OnPropertyChanged(nameof(TweakGroups));
        OnPropertyChanged(nameof(Profiles));
        Bundles.Clear();
        foreach (var b in AppHost.Apps.Bundles)
        {
            Bundles.Add(new BundleViewModel(b));
        }

        if (Report is not null)
        {
            FillSystem(Report);
        }
    }

    [RelayCommand]
    private static void RestartAsAdmin()
    {
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
        Application.Current.Shutdown();
    }

    // ---------- load ----------
    [ObservableProperty]
    private bool _scanning;

    [ObservableProperty]
    private DateTime? _lastScan;

    public string LastScanText => Scanning ? (Localized.Language == "en" ? "Scanning in background…" : "Arka planda taranıyor…")
        : LastScan is not { } t ? string.Empty
        : Localized.Language == "en" ? $"Last scan: {t:dd.MM HH:mm}" : $"Son tarama: {t:dd.MM HH:mm}";

    partial void OnLastScanChanged(DateTime? value) => OnPropertyChanged(nameof(LastScanText));

    partial void OnScanningChanged(bool value) => OnPropertyChanged(nameof(LastScanText));

    /// <summary>
    /// Opens instantly from the last scan (cache) and refreshes in the background; the full scan only
    /// blocks the UI on the very first start.
    /// </summary>
    public async Task LoadAsync()
    {
        var cached = AppHost.ScreenshotMode ? null : ScanCache.Load();
        if (cached is not null)
        {
            Loading = false;
            await LoadFromAsync(cached.Report, cached.Installed);
            LastScan = cached.Time;
            Bg.Fire(RescanAsync(), "RescanAsync()");
            return;
        }

        Loading = true;
        var report = await Task.Run(() => SystemInspector.Inspect(AppHost.Registry));
        var installed = await Task.Run(() => InstalledSoftware.List().Select(p => p.Name).ToList());
        ScanCache.Save(report, installed);
        LastScan = DateTime.Now;
        await LoadFromAsync(report, installed);
    }

    /// <summary>Re-scans hardware, state and installed apps without rebuilding the UI or losing selections.</summary>
    [RelayCommand]
    private async Task RescanAsync()
    {
        if (Scanning)
        {
            return;
        }

        Scanning = true;
        try
        {
            var report = await Task.Run(() => SystemInspector.Inspect(AppHost.Registry));
            var installed = await Task.Run(() => InstalledSoftware.List().Select(p => p.Name).ToList());
            ScanCache.Save(report, installed);
            Report = report;
            FillSystem(report);
            foreach (var a in Apps)
            {
                var now = InstallQueue.IsInstalled(a.Item, installed);
                if (now && a.IsSelected)
                {
                    a.IsSelected = false;
                }

                a.IsInstalled = now;
            }

            LoadGpuDrivers();
            OnPropertyChanged(nameof(MissingCount));
            OnPropertyChanged(nameof(Machine));
            SelectionChanged();
            LastScan = DateTime.Now;
            Bg.Fire(RefreshTweakStateAsync(), "RefreshTweakStateAsync()");
        }
        finally
        {
            Scanning = false;
        }
    }

    private async Task LoadFromAsync(SystemReport report, IReadOnlyList<string> installed)
    {
        Report = report;
        FillSystem(report);

        Apps.Clear();
        Runtimes.Clear();
        foreach (var item in AppHost.Apps.Apps)
        {
            var vm = new AppItemViewModel(item, InstallQueue.IsInstalled(item, installed));
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(AppItemViewModel.IsSelected))
                {
                    SelectionChanged();
                }
            };
            if (item.IsRuntime)
            {
                vm.IsSelected = !vm.IsInstalled && (item.Recommended || item.Id == "java21");
                Runtimes.Add(vm);
            }

            Apps.Add(vm);
        }

        Tweaks.Clear();
        foreach (var t in AppHost.Tweaks.Tweaks)
        {
            var vm = new TweakViewModel(t, TweakEngine.Incompatibility(t, Machine));
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TweakViewModel.IsSelected))
                {
                    OnPropertyChanged(nameof(SelectedTweakCount));
                }
            };
            Tweaks.Add(vm);
        }

        LoadGpuDrivers();
        if (AutoScanDrivers || AppHost.ScreenshotMode)
        {
            Bg.Fire(ScanDriversAsync(), "ScanDriversAsync()");
        }

        LoadHistory();
        LoadProfiles();
        LoadStartup();
        RefreshBoost();
        RefreshRunning();
        StartGpuSensors();
        LoadSystemTweaks();
        LoadDisplayFeatures();
        RefreshMemory();
        Bg.Fire(LoadCrashesAsync(), "LoadCrashesAsync()");
        Bg.Fire(LoadUserBackupSourcesAsync(), "LoadUserBackupSourcesAsync()");
        Bg.Fire(RefreshGpuAsync(), "RefreshGpuAsync()");
        Bg.Fire(ScanLibraryAsync(), "ScanLibraryAsync()");
        Profile = ProfileOptions.Contains(DefaultProfile) ? DefaultProfile : report.Hardware.IsLaptop ? "laptop" : "balanced";
        ApplyProfileSelection();
        var tweakState = RefreshTweakStateAsync(); // runs in the background
        if (AppHost.ScreenshotMode)
        {
            await tweakState;
        }

        if (!AppHost.ScreenshotMode)
        {
            GameMonitor.PruneSessions(SessionDays);
        }

        Sessions.Clear();
        foreach (var s in GameMonitor.LoadSessions())
        {
            Sessions.Add(new SessionViewModel(s));
        }

        SelectedSession = Sessions.FirstOrDefault();
        LoadBackups();

        OnPropertyChanged(nameof(CatalogGroups));
        OnPropertyChanged(nameof(PopularApps));
        OnPropertyChanged(nameof(FreeText));
        SelectionChanged();
        OnPropertyChanged(nameof(MissingCount));
        OnPropertyChanged(nameof(TweakGroups));
        OnPropertyChanged(nameof(Machine));
        Loading = false;
        if (AppHost.ScreenshotMode)
        {
            await LoadUpgradesAsync();
        }
        else
        {
            Bg.Fire(LoadUpgradesAsync(), "LoadUpgradesAsync()");
        }

        if (!AppHost.ScreenshotMode)
        {
            Bg.Fire(LoadMaintenanceStateAsync(), "LoadMaintenanceStateAsync()");
        }

        if (AutoUpdate && !AppHost.ScreenshotMode)
        {
            Bg.Fire(CheckUpdatesAsync(), "CheckUpdatesAsync()");
        }

        if (AutoMonitor && !AppHost.ScreenshotMode && AppHost.IsAdmin)
        {
            await ToggleMonitorAsync();
        }
    }

    private async Task RefreshTweakStateAsync()
    {
        var engine = AppHost.CreateEngine();
        foreach (var t in Tweaks.Where(t => t.IsCompatible))
        {
            try
            {
                var lines = await engine.PreviewAsync(t.Def);
                t.State = lines.All(l => l.AlreadyApplied) ? "✓ " + Loc.T("Opt.Applied") : string.Empty;
            }
            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or FormatException or NotSupportedException)
            {
                t.State = string.Empty;
            }
        }
    }

    private void FillSystem(SystemReport r)
    {
        SystemRows.Clear();
        var hw = r.Hardware;
        SystemRows.Add(new(Loc.T("Sys.Os"), $"{r.Os.Name} · {r.Os.DisplayVersion} · Build {r.Os.FullBuild} · {r.Os.Architecture}"));
        SystemRows.Add(new(Loc.T("Sys.Cpu"), $"{hw.Cpu.Name} · {hw.Cpu.Cores}C/{hw.Cpu.Threads}T · {hw.Cpu.MaxClockMhz} MHz"));
        foreach (var g in hw.Gpus)
        {
            SystemRows.Add(new(Loc.T("Sys.Gpu"), $"{g.Name} · {g.VramBytes / 1073741824.0:0.#} GB · {g.DriverVersion} ({g.DriverDate:dd.MM.yyyy})"));
        }

        SystemRows.Add(new(Loc.T("Sys.Ram"), $"{hw.Ram.TotalBytes / 1073741824.0:0} GB · {hw.Ram.ModuleCount}× · {hw.Ram.ConfiguredSpeedMhz} / {hw.Ram.RatedSpeedMhz} MHz" + (hw.Ram.LikelyXmpOff ? " ⚠ XMP" : string.Empty)));
        foreach (var d in hw.Disks)
        {
            SystemRows.Add(new(Loc.T("Sys.Disks"), $"{d.Model} · {d.MediaType} {d.BusType} · {d.SizeBytes / 1e9:0} GB · {d.Health}"));
        }

        foreach (var v in hw.Volumes)
        {
            SystemRows.Add(new("  " + v.Letter, $"{v.FreeBytes / 1073741824.0:0} GB / {v.TotalBytes / 1073741824.0:0} GB · %{v.FreePercent:0}"));
        }

        foreach (var d in hw.Displays)
        {
            SystemRows.Add(new(Loc.T("Sys.Displays"), $"{d.Name} · {d.Width}×{d.Height} · {d.CurrentHz} Hz (max {d.MaxHz} Hz)"));
        }

        SystemRows.Add(new(Loc.T("Sys.Board"), $"{hw.Motherboard} · {hw.Bios}"));
        var st = r.State;
        string YesNo(bool b) => b ? "✓" : "✗";
        SystemRows.Add(new(Loc.T("Sys.State"), $"Plan: {st.ActivePowerPlan} · Game Mode {YesNo(st.GameMode)} · HAGS {YesNo(st.Hags)} · VBS {YesNo(st.VbsRunning)} · Game DVR {YesNo(st.GameDvr)} · Defender {YesNo(st.DefenderRealtime)}"));

        Warnings.Clear();
        foreach (var w in r.Warnings)
        {
            Warnings.Add(new WarningRow(w.Severity.ToString(), w.Text, w.FixTweakId));
        }

        OnPropertyChanged(nameof(OsText));
        OnPropertyChanged(nameof(CpuText));
        OnPropertyChanged(nameof(GpuText));
        OnPropertyChanged(nameof(RamText));
        OnPropertyChanged(nameof(HealthScore));
    }

    public static bool RequireAdmin()
    {
        if (AppHost.IsAdmin || AppHost.ScreenshotMode)
        {
            return true;
        }

        if (MessageBox.Show(Loc.T("Admin.Needed") + "\n\n" + Loc.T("Admin.Restart") + "?", "SetupPack", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            RestartAsAdminCommandStatic();
        }

        return false;
    }

    private static void RestartAsAdminCommandStatic()
    {
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
        Application.Current.Shutdown();
    }
}
