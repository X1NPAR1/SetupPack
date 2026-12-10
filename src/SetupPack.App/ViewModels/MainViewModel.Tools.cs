using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Core.Models;
using SetupPack.Reporting;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

public partial class CleanRowViewModel(CleanTarget t) : ObservableObject
{
    public CleanTarget Target { get; } = t;

    public string Name => Target.Name.Text;

    public string Description => Target.Description.Text;

    [ObservableProperty]
    private bool _isSelected = t.Recommended;

    [ObservableProperty]
    private long _bytes;

    [ObservableProperty]
    private string _info = "…";
}

public sealed record DnsRow(string Name, string Servers, string Avg, string Success, bool Fastest, bool Current, string Id);

public sealed record PingRow(string Name, string Avg, string Jitter, string Loss, string Quality);

/// <summary>Tools page: cleanup, DNS benchmark, ping, speed test, large files, battery, maintenance, system report.</summary>
public partial class MainViewModel
{
    private static readonly HttpClient ToolsHttp = new() { Timeout = TimeSpan.FromMinutes(2) };

    // ---------- cleanup ----------
    public ObservableCollection<CleanRowViewModel> CleanRows { get; } = new(Cleaner.Targets.Select(t => new CleanRowViewModel(t)));

    [ObservableProperty]
    private string _cleanStatus = string.Empty;

    [ObservableProperty]
    private bool _toolBusy;

    public string CleanTotalText => FormatMb(CleanRows.Where(r => r.IsSelected).Sum(r => r.Bytes) / 1048576.0);

    [RelayCommand]
    private async Task ScanCleanupAsync()
    {
        ToolBusy = true;
        CleanStatus = Localized.Language == "en" ? "Measuring…" : "Ölçülüyor…";
        foreach (var r in CleanRows)
        {
            var s = await Task.Run(() => Cleaner.Scan(r.Target));
            r.Bytes = s.Bytes;
            r.Info = $"{FormatMb(s.Bytes / 1048576.0)} · {s.Files} " + (Localized.Language == "en" ? "files" : "dosya");
        }

        OnPropertyChanged(nameof(CleanTotalText));
        CleanStatus = (Localized.Language == "en" ? "Selected: " : "Seçili: ") + CleanTotalText;
        ToolBusy = false;
    }

    [RelayCommand]
    private async Task CleanAsync()
    {
        var rows = CleanRows.Where(r => r.IsSelected).ToList();
        if (rows.Count == 0 || (rows.Any(r => r.Target.NeedsAdmin) && !RequireAdmin()))
        {
            return;
        }

        ToolBusy = true;
        long freed = 0;
        var notes = new List<string>();
        foreach (var r in rows)
        {
            CleanStatus = (Localized.Language == "en" ? "Cleaning " : "Temizleniyor: ") + r.Name;
            var res = await Task.Run(() => Cleaner.Clean(r.Target));
            freed += res.FreedBytes;
            if (res.Note is not null)
            {
                notes.Add($"{r.Name}: {res.Note}");
            }

            Log.Info($"Clean {r.Target.Id}: freed {res.FreedBytes} deleted {res.Deleted} skipped {res.Skipped} {res.Note}");
        }

        CleanStatus = (Localized.Language == "en" ? $"✓ Freed {FormatMb(freed / 1048576.0)}" : $"✓ {FormatMb(freed / 1048576.0)} boşaltıldı")
            + (notes.Count > 0 ? " · " + string.Join(" · ", notes) : string.Empty);
        ToolBusy = false;
        await ScanCleanupAsync();
        CleanStatus = (Localized.Language == "en" ? $"✓ Freed {FormatMb(freed / 1048576.0)}" : $"✓ {FormatMb(freed / 1048576.0)} boşaltıldı")
            + (notes.Count > 0 ? " · " + string.Join(" · ", notes) : string.Empty);
        Bg.Fire(RescanAsync(), "RescanAsync()");
    }

    // ---------- DNS benchmark ----------
    public ObservableCollection<DnsRow> DnsRows { get; } = [];

    [ObservableProperty]
    private string _dnsStatus = string.Empty;

    private DnsResult? _fastestDns;

    [RelayCommand]
    private async Task BenchmarkDnsAsync()
    {
        ToolBusy = true;
        DnsStatus = Localized.Language == "en" ? "Testing DNS servers…" : "DNS sunucuları test ediliyor…";
        var current = NetTools.CurrentDnsServers();
        var providers = NetTools.Providers.ToList();
        foreach (var c in current.Where(c => providers.All(p => p.Primary != c && p.Secondary != c)).Take(1))
        {
            providers.Add(new DnsProvider("current", Localized.Language == "en" ? "Current (router/ISP)" : "Mevcut (modem/ISS)", c, null));
        }

        var results = await NetTools.BenchmarkDnsAsync(providers, rounds: 2);
        _fastestDns = results.FirstOrDefault(r => r.Usable && r.Provider.Id != "current");
        DnsRows.Clear();
        foreach (var r in results)
        {
            DnsRows.Add(new DnsRow(r.Provider.Name, r.Provider.Primary, r.Usable ? $"{r.AvgMs:0} ms" : "—", Loc.Pct(r.SuccessRate),
                r == _fastestDns, current.Contains(r.Provider.Primary), r.Provider.Id));
        }

        DnsStatus = _fastestDns is null ? "✗" : (Localized.Language == "en" ? $"Fastest: {_fastestDns.Provider.Name} ({_fastestDns.AvgMs:0} ms)" : $"En hızlı: {_fastestDns.Provider.Name} ({_fastestDns.AvgMs:0} ms)");
        ToolBusy = false;
    }

    /// <summary>Applies the fastest DNS through the tweak engine (journaled; Backups → Revert restores DHCP/old DNS).</summary>
    [RelayCommand]
    private async Task ApplyFastestDnsAsync()
    {
        if (_fastestDns is null || !RequireAdmin())
        {
            return;
        }

        var p = _fastestDns.Provider;
        var t = DnsTweak(p);
        var r = await AppHost.CreateEngine().ApplyAsync(t, Machine, "dns-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        DnsStatus = r.Outcome is TweakOutcome.Applied or TweakOutcome.AlreadyApplied ? $"✓ DNS → {p.Name}" : "✗ " + r.Message;
        Log.Info($"DNS apply {p.Name}: {r.Outcome} {r.Message}");
        LoadBackups();
    }

    /// <summary>Deterministic per-provider DNS tweak, also part of AllTweaks so it stays revertible after a restart.</summary>
    public static TweakDefinition DnsTweak(DnsProvider p) => new()
    {
        Id = "network.dns." + p.Id,
        Category = "Network",
        Name = new Localized($"DNS: {p.Name}", $"DNS: {p.Name}"),
        Description = new Localized("DNS hız testinde en hızlı çıkan sunucu.", "Fastest server in the DNS benchmark."),
        Actions = [new TweakAction { Type = TweakActionType.Dns, Servers = p.Primary + (p.Secondary is null ? string.Empty : "," + p.Secondary) }],
    };

    // ---------- ping ----------
    public ObservableCollection<PingRow> PingRows { get; } = [];

    [ObservableProperty]
    private string _pingStatus = string.Empty;

    [RelayCommand]
    private async Task RunPingAsync()
    {
        ToolBusy = true;
        PingRows.Clear();
        var en = Localized.Language == "en";
        foreach (var (name, host) in NetTools.GameHosts)
        {
            PingStatus = (en ? "Pinging " : "Ölçülüyor: ") + name;
            var r = await NetTools.PingAsync(host, 10);
            var quality = r.LossPercent >= 100 ? "✗" : r.AvgMs < 40 && r.JitterMs < 5 && r.LossPercent == 0 ? (en ? "Excellent" : "Mükemmel")
                : r.AvgMs < 80 && r.LossPercent < 2 ? (en ? "Good" : "İyi") : (en ? "Weak" : "Zayıf");
            PingRows.Add(new PingRow(name, r.LossPercent >= 100 ? "—" : $"{r.AvgMs:0} ms", $"{r.JitterMs:0.0} ms", Loc.Pct(r.LossPercent), quality));
        }

        PingStatus = en ? "✓ Done" : "✓ Tamamlandı";
        ToolBusy = false;
    }

    // ---------- speed test ----------
    [ObservableProperty]
    private string _speedText = "—";

    [ObservableProperty]
    private double _speedProgress;

    [RelayCommand]
    private async Task RunSpeedTestAsync()
    {
        ToolBusy = true;
        SpeedText = Localized.Language == "en" ? "Measuring…" : "Ölçülüyor…";
        try
        {
            var r = await NetTools.DownloadSpeedAsync(ToolsHttp, 50_000_000, new Progress<double>(p => SpeedProgress = p));
            SpeedText = $"{r.Mbps:0.0} Mbps";
            Log.Info($"Speed test {r.Mbps:0.0} Mbps");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            SpeedText = "✗ " + ex.Message;
        }

        ToolBusy = false;
    }

    // ---------- large files ----------
    public ObservableCollection<LargeFile> LargeFiles { get; } = [];

    [ObservableProperty]
    private string _largeDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";

    public string[] Drives => DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.Name).ToArray();

    [ObservableProperty]
    private string _largeStatus = string.Empty;

    [RelayCommand]
    private async Task FindLargeFilesAsync()
    {
        ToolBusy = true;
        LargeStatus = Localized.Language == "en" ? "Scanning drive… (can take a minute)" : "Disk taranıyor… (bir dakika sürebilir)";
        var list = await Task.Run(() => SystemTools.FindLargeFiles(LargeDrive, 50));
        LargeFiles.Clear();
        foreach (var f in list)
        {
            LargeFiles.Add(f);
        }

        LargeStatus = $"✓ {list.Count} · {FormatMb(list.Sum(f => f.Bytes) / 1048576.0)}";
        ToolBusy = false;
    }

    [RelayCommand]
    private static void OpenFileLocation(LargeFile f) => SystemTools.OpenInExplorer(f.Path);

    // ---------- battery ----------
    [ObservableProperty]
    private string _batteryText = string.Empty;

    [RelayCommand]
    private async Task CheckBatteryAsync()
    {
        var en = Localized.Language == "en";
        var list = await SystemTools.BatteryAsync(AppHost.Runner);
        BatteryText = list.Count == 0
            ? (en ? "No battery (desktop PC)." : "Pil yok (masaüstü bilgisayar).")
            : string.Join("\n", list.Select(b => en
                ? $"{b.Name}: health %{b.HealthPercent:0} (wear %{b.WearPercent:0}) · {b.FullMwh / 1000.0:0.0} / {b.DesignMwh / 1000.0:0.0} Wh · {b.CycleCount} cycles"
                : $"{b.Name}: sağlık %{b.HealthPercent:0} (yıpranma %{b.WearPercent:0}) · {b.FullMwh / 1000.0:0.0} / {b.DesignMwh / 1000.0:0.0} Wh · {b.CycleCount} döngü"));
    }

    // ---------- weekly maintenance ----------
    [ObservableProperty]
    private bool _maintenanceEnabled;

    [ObservableProperty]
    private string _maintenanceStatus = string.Empty;

    private bool _maintenanceLoading;

    public async Task LoadMaintenanceStateAsync()
    {
        _maintenanceLoading = true;
        MaintenanceEnabled = !AppHost.ScreenshotMode && await SystemTools.IsMaintenanceEnabledAsync(AppHost.Runner);
        _maintenanceLoading = false;
    }

    partial void OnMaintenanceEnabledChanged(bool value)
    {
        if (_maintenanceLoading || AppHost.ScreenshotMode)
        {
            return;
        }

        Bg.Fire(SetMaintenanceAsync(value), "SetMaintenanceAsync(value)");
    }

    private async Task SetMaintenanceAsync(bool on)
    {
        if (!RequireAdmin())
        {
            _maintenanceLoading = true;
            MaintenanceEnabled = !on;
            _maintenanceLoading = false;
            return;
        }

        var ok = on ? await SystemTools.EnableMaintenanceAsync(AppHost.Runner, Environment.ProcessPath!) : await SystemTools.DisableMaintenanceAsync(AppHost.Runner);
        MaintenanceStatus = ok ? "✓" : "✗";
        Log.Info($"Maintenance task {(on ? "enabled" : "disabled")}: {ok}");
    }

    // ---------- system report ----------
    [RelayCommand]
    private void ExportSystemReport()
    {
        var en = Localized.Language == "en";
        var report = new RunReport(
            en ? "SetupPack system report" : "SetupPack sistem raporu",
            DateTime.Now,
            SystemRows.Select(r => (r.Key, r.Value)).ToList(),
            [(en ? "Health" : "Sağlık", $"{HealthScore}/100"), (en ? "Warnings" : "Uyarı", Warnings.Count.ToString()), (en ? "Missing" : "Eksik", MissingCount.ToString())],
            [new ReportSection(en ? "Warnings" : "Uyarılar", Warnings.Select(w => new ReportRow(w.Severity, w.Text, string.Empty)).ToList()),
             new ReportSection(en ? "Startup apps" : "Başlangıç uygulamaları", StartupItems.Select(s => new ReportRow(s.Enabled ? "✓" : "—", s.Name, s.Source)).ToList()),
             new ReportSection(en ? "Missing components" : "Eksik bileşenler", Runtimes.Where(r => !r.IsInstalled).Select(r => new ReportRow("↷", r.Name, r.Item.WingetId)).ToList())],
            []);
        var path = HtmlReport.Save(report, AppHost.ReportsDir);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        Log.Info("System report " + path);
    }
}
