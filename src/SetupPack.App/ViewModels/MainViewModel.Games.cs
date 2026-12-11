using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Core.Models;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

public partial class AppProfileViewModel : ObservableObject
{
    public AppProfileViewModel(AppProfile p)
    {
        ExePath = p.ExePath;
        _gpu = p.GpuHighPerformance;
        _fso = p.DisableFullscreenOptimizations;
        _priority = p.HighPriority;
        _network = p.NetworkPriority;
        _defender = p.DefenderExclusion;
        _admin = p.RunAsAdmin;
        _dpi = p.DpiOverride;
        Icon = ExeIcon.Get(p.ExePath);
    }

    public string ExePath { get; }

    public string Name => Path.GetFileNameWithoutExtension(ExePath);

    public ImageSource? Icon { get; }

    [ObservableProperty] private bool _gpu;
    [ObservableProperty] private bool _fso;
    [ObservableProperty] private bool _priority;
    [ObservableProperty] private bool _network;
    [ObservableProperty] private bool _defender;
    [ObservableProperty] private bool _admin;
    [ObservableProperty] private bool _dpi;
    [ObservableProperty] private string _state = string.Empty;

    public AppProfile ToProfile() => new()
    {
        ExePath = ExePath,
        GpuHighPerformance = Gpu,
        DisableFullscreenOptimizations = Fso,
        HighPriority = Priority,
        NetworkPriority = Network,
        DefenderExclusion = Defender,
        RunAsAdmin = Admin,
        DpiOverride = Dpi,
    };
}

public sealed record RunningApp(string Name, string Title, string Path, ImageSource? Icon);

/// <summary>"Games" page: per-application performance profiles (journaled, revertible).</summary>
public partial class MainViewModel
{
    private static readonly string ProfilesFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SetupPack", "app-profiles.json");

    public ObservableCollection<AppProfileViewModel> AppProfiles { get; } = [];

    public ObservableCollection<RunningApp> RunningApps { get; } = [];

    /// <summary>Games found in Steam, Epic, GOG, Riot and Battle.net libraries; "Add" makes a profile for the game's exe.</summary>
    public ObservableCollection<RunningApp> LibraryGames { get; } = [];

    [ObservableProperty]
    private string _libraryStatus = string.Empty;

    [RelayCommand]
    private async Task ScanLibraryAsync()
    {
        LibraryStatus = Loc.T("Gm.LibraryScanning");
        var games = await Task.Run(Detection.GameLibrary.Scan);
        LibraryGames.Clear();
        foreach (var g in games.Where(g => g.Exe is not null))
        {
            var size = g.SizeBytes > 0 ? $" · {g.SizeBytes / 1073741824.0:0.#} GB" : string.Empty;
            LibraryGames.Add(new RunningApp(g.Name, g.Store + size, g.Exe!, ExeIcon.Get(g.Exe!)));
        }

        LibraryStatus = Loc.F("Gm.LibraryFound", LibraryGames.Count, string.Join(", ", games.Select(g => g.Store).Distinct()));
    }

    [ObservableProperty]
    private string _profileStatus = string.Empty;

    /// <summary>Catalog tweaks plus every per-app tweak, so journal entries of both can be reverted.</summary>
    public IReadOnlyList<TweakDefinition> AllTweaks =>
        AppHost.Tweaks.Tweaks.Concat(AppProfiles.SelectMany(p => AppProfileTweaks.Build(p.ToProfile() with
        {
            GpuHighPerformance = true, DisableFullscreenOptimizations = true, HighPriority = true, NetworkPriority = true, DefenderExclusion = true,
        }))).Concat(StartupTweakDefs).Append(DisplayTweaks.MaxRefresh()).Concat(NetTools.Providers.Select(DnsTweak)).Concat(SystemTweaks.RevertDefinitions()).ToList();

    public void LoadProfiles()
    {
        AppProfiles.Clear();
        foreach (var p in AppProfileTweaks.Load(ProfilesFile))
        {
            AppProfiles.Add(new AppProfileViewModel(p));
        }

        RefreshProfileStates();
    }

    [RelayCommand]
    private void RefreshRunning()
    {
        RunningApps.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses().OrderBy(p => p.ProcessName))
        {
            using (p)
            {
                try
                {
                    if (p.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(p.MainWindowTitle) || p.Id == Environment.ProcessId)
                    {
                        continue;
                    }

                    var path = p.MainModule?.FileName;
                    if (path is null || path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase) || !seen.Add(path))
                    {
                        continue;
                    }

                    RunningApps.Add(new RunningApp(p.ProcessName, AppHost.ScreenshotMode ? Path.GetFileName(path) : p.MainWindowTitle, path, ExeIcon.Get(path)));
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException)
                {
                    // protected or exited process
                }
            }
        }
    }

    [RelayCommand]
    private void AddRunning(RunningApp app) => AddProfile(app.Path);

    [RelayCommand]
    private void BrowseExe()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Program (*.exe)|*.exe",
            Title = Localized.Language == "en" ? "Choose a game or program" : "Bir oyun veya program seçin",
        };
        if (dlg.ShowDialog() == true)
        {
            AddProfile(dlg.FileName);
        }
    }

    private void AddProfile(string exe)
    {
        if (AppProfiles.Any(p => p.ExePath.Equals(exe, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        AppProfiles.Insert(0, new AppProfileViewModel(new AppProfile { ExePath = exe }));
        SaveProfiles();
    }

    [RelayCommand]
    private async Task ApplyProfileAsync(AppProfileViewModel vm)
    {
        var needsAdmin = vm.Priority || vm.Network || vm.Defender;
        if (needsAdmin && !RequireAdmin())
        {
            return;
        }

        SaveProfiles();
        var engine = AppHost.CreateEngine();

        // Options switched off: revert their earlier changes first.
        var on = AppProfileTweaks.Build(vm.ToProfile()).Select(t => t.Id).ToHashSet();
        foreach (var id in AllTweaks.Where(t => t.Id.StartsWith(vm.ToProfile().IdPrefix, StringComparison.Ordinal) && !on.Contains(t.Id)).Select(t => t.Id))
        {
            await engine.RevertAsync(AllTweaks, id);
        }

        var ok = 0;
        var failed = new List<string>();
        foreach (var t in AppProfileTweaks.Build(vm.ToProfile()))
        {
            var r = await engine.ApplyAsync(t, Machine, "app-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            if (r.Outcome is TweakOutcome.Applied or TweakOutcome.AlreadyApplied)
            {
                ok++;
            }
            else
            {
                failed.Add(r.Message);
            }
        }

        // Also raise the priority of a running instance right away.
        if (vm.Priority)
        {
            foreach (var p in Process.GetProcessesByName(vm.Name))
            {
                using (p)
                {
                    try
                    {
                        p.PriorityClass = ProcessPriorityClass.High;
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException)
                    {
                    }
                }
            }
        }

        vm.State = failed.Count == 0 ? $"✓ {ok}" : $"✗ {string.Join("; ", failed)}";
        ProfileStatus = vm.State;
        LoadBackups();
    }

    [RelayCommand]
    private async Task RevertProfileAsync(AppProfileViewModel vm)
    {
        var prefix = vm.ToProfile().IdPrefix;
        var engine = AppHost.CreateEngine();
        var n = 0;
        foreach (var id in AllTweaks.Where(t => t.Id.StartsWith(prefix, StringComparison.Ordinal)).Select(t => t.Id))
        {
            n += (await engine.RevertAsync(AllTweaks, id)).Count;
        }

        vm.State = Localized.Language == "en" ? $"Reverted ({n})" : $"Geri alındı ({n})";
        LoadBackups();
    }

    [RelayCommand]
    private async Task RemoveProfileAsync(AppProfileViewModel vm)
    {
        await RevertProfileAsync(vm);
        AppProfiles.Remove(vm);
        SaveProfiles();
    }

    private void SaveProfiles()
    {
        if (!AppHost.ScreenshotMode)
        {
            AppProfileTweaks.Save(ProfilesFile, AppProfiles.Select(p => p.ToProfile()));
        }
    }

    private void RefreshProfileStates()
    {
        var active = AppHost.Journal.Active().Select(e => e.TweakId).ToHashSet();
        foreach (var p in AppProfiles)
        {
            var n = active.Count(id => id.StartsWith(p.ToProfile().IdPrefix, StringComparison.Ordinal));
            p.State = n > 0 ? (Localized.Language == "en" ? $"✓ Active ({n})" : $"✓ Etkin ({n})") : string.Empty;
        }
    }
}

/// <summary>Extracts a program's own icon for display.</summary>
public static class ExeIcon
{
    public static ImageSource? Get(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null)
            {
                return null;
            }

            var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, System.Windows.Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
