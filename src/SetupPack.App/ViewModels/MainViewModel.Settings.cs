using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using SetupPack.Core.Models;
using SetupPack.Installer;

namespace SetupPack.App.ViewModels;

public sealed record HistoryEntry(string AppId, string Name, InstallStatus Status, string Detail, DateTime When, double SizeMb);

public sealed record HistoryRow(AppItemViewModel? App, HistoryEntry Entry)
{
    public string Name => Entry.Name;

    public string When => Entry.When.ToString("dd.MM HH:mm");

    public string Status => Entry.Status.ToString();

    public string StatusText => Entry.Status switch
    {
        InstallStatus.Completed => Localized.Language == "en" ? "Installed" : "Kuruldu",
        InstallStatus.Skipped => Localized.Language == "en" ? "Up to date" : "Güncel",
        _ => Localized.Language == "en" ? "Error" : "Hata",
    };

    public string Size => MainViewModel.FormatMb(Entry.SizeMb);
}

/// <summary>Settings page and download history.</summary>
public partial class MainViewModel
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static readonly string HistoryFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SetupPack", "downloads.json");

    public ObservableCollection<HistoryRow> History { get; } = [];

    public int[] HistoryDayOptions { get; } = [1, 3, 7, 30, 365];

    public string[] ProfileOptions => AppHost.Tweaks.Profiles.Select(p => p.Id).ToArray();

    [ObservableProperty]
    private int _historyDays = int.TryParse(Settings.Get("historyDays"), out var d) ? d : 3;

    [ObservableProperty]
    private bool _minimizeToTray = Settings.Get("minimizeToTray") != "false";

    [ObservableProperty]
    private bool _autoScanDrivers = Settings.Get("autoScanDrivers") != "false";

    [ObservableProperty]
    private bool _autoMonitor = Settings.Get("autoMonitor") == "true";

    [ObservableProperty]
    private bool _notifications = Settings.Get("notifications") != "false";

    [ObservableProperty]
    private bool _confirmRun = Settings.Get("confirmRun") != "false";

    [ObservableProperty]
    private bool _askLocation = Settings.Get("askLocation") != "false";

    [ObservableProperty]
    private string _defaultProfile = Settings.Get("defaultProfile") is { Length: > 0 } p ? p : "balanced";

    [ObservableProperty]
    private bool _startWithWindows = IsInStartup();

    public int[] SessionDayOptions { get; } = [7, 30, 90, 365];

    [ObservableProperty]
    private int _sessionDays = int.TryParse(Settings.Get("sessionDays"), out var sd) ? sd : 30;

    partial void OnSessionDaysChanged(int value) => Settings.Save("sessionDays", value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    partial void OnHistoryDaysChanged(int value)
    {
        Settings.Save("historyDays", value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        LoadHistory();
    }

    partial void OnMinimizeToTrayChanged(bool value) => Settings.Save("minimizeToTray", value ? "true" : "false");

    partial void OnAutoScanDriversChanged(bool value) => Settings.Save("autoScanDrivers", value ? "true" : "false");

    partial void OnAutoMonitorChanged(bool value) => Settings.Save("autoMonitor", value ? "true" : "false");

    partial void OnNotificationsChanged(bool value) => Settings.Save("notifications", value ? "true" : "false");

    partial void OnConfirmRunChanged(bool value) => Settings.Save("confirmRun", value ? "true" : "false");

    partial void OnAskLocationChanged(bool value) => Settings.Save("askLocation", value ? "true" : "false");

    partial void OnDefaultProfileChanged(string value) => Settings.Save("defaultProfile", value);

    /// <summary>Per-user Run key: starts SetupPack minimized to the tray at sign-in.</summary>
    partial void OnStartWithWindowsChanged(bool value)
    {
        if (AppHost.ScreenshotMode)
        {
            return;
        }

        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (value)
        {
            key.SetValue("SetupPack", $"\"{Environment.ProcessPath}\" --tray");
        }
        else
        {
            key.DeleteValue("SetupPack", throwOnMissingValue: false);
        }
    }

    public static bool IsInStartup()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue("SetupPack") is not null;
    }

    [RelayCommand]
    private static void OpenLogs()
    {
        System.IO.Directory.CreateDirectory(Log.Dir);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Log.Dir) { UseShellExecute = true });
    }

    [RelayCommand]
    private void ClearHistory()
    {
        SaveHistory([]);
        LoadHistory();
    }

    public void AddHistory(InstallJob job)
    {
        if (job.Status is not (InstallStatus.Completed or InstallStatus.Skipped or InstallStatus.Failed))
        {
            return;
        }

        if (AppHost.ScreenshotMode)
        {
            _screenshotHistory.Add(new HistoryEntry(job.Item.Id, job.Item.Name, job.Status, job.Detail, DateTime.Now, job.Item.SizeMb));
            return;
        }

        var all = ReadHistory().ToList();
        all.Add(new HistoryEntry(job.Item.Id, job.Item.Name, job.Status, job.Detail, DateTime.Now, job.Item.SizeMb));
        SaveHistory(all.Where(h => h.When > DateTime.Now.AddDays(-365)).ToList());
    }

    public void LoadHistory()
    {
        History.Clear();
        foreach (var h in ReadHistory().Where(h => h.When >= DateTime.Now.AddDays(-HistoryDays)).OrderByDescending(h => h.When))
        {
            History.Add(new HistoryRow(Apps.FirstOrDefault(a => a.Item.Id == h.AppId), h));
        }
    }

    private readonly List<HistoryEntry> _screenshotHistory = [];

    private List<HistoryEntry> ReadHistory()
    {
        if (AppHost.ScreenshotMode)
        {
            return _screenshotHistory;
        }

        try
        {
            return File.Exists(HistoryFile) ? JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(HistoryFile)) ?? [] : [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static void SaveHistory(List<HistoryEntry> items)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(HistoryFile)!);
        File.WriteAllText(HistoryFile, JsonSerializer.Serialize(items));
    }
}
