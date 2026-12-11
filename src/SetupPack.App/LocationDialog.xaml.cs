using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using SetupPack.Core.Models;
using SetupPack.Installer;

namespace SetupPack.App;

/// <summary>One app's install folder in <see cref="LocationDialog"/>; an empty path means the installer's default.</summary>
public partial class LocationRow : ObservableObject
{
    public required AppItem Item { get; init; }

    public string Name => Item.Name;

    public string SizeText => "~" + ViewModels.MainViewModel.FormatMb(Item.EstimatedDiskMb);

    public bool Movable => InstallQueue.SupportsCustomLocation(Item);

    public string Hint => Loc.T(Movable ? "Loc.HintMovable" : "Loc.HintFixed");

    public static string BrowseText => Loc.T("Loc.Browse");

    [ObservableProperty]
    private string _path = string.Empty;

    public string Drive => (System.IO.Path.GetPathRoot(Movable && Path.Length > 0 ? Path : Environment.SystemDirectory) ?? "C:\\").ToUpperInvariant();
}

/// <summary>
/// Asked before every install: where each app goes (Discord to C:, Steam to D:…). Choices are remembered per app
/// and offered again next time. Runtimes and Store apps always go to the system location and are shown locked.
/// </summary>
public partial class LocationDialog : Window
{
    private readonly ObservableCollection<LocationRow> _rows = [];

    public LocationDialog(IEnumerable<AppItem> apps, string? installRoot)
    {
        InitializeComponent();
        Title = "SetupPack · " + Loc.T("Loc.Title");
        TitleText.Text = Loc.T("Loc.Title");
        DescText.Text = Loc.T("Loc.Desc");
        AllText.Text = Loc.T("Loc.AllDesc");
        AllButton.Content = Loc.T("Loc.All");
        DefaultAllButton.Content = Loc.T("Loc.DefaultAll");
        AskAgain.Content = Loc.T("Loc.AskAgain");
        StartButton.Content = Loc.T("Loc.Start");
        CancelButton.Content = Loc.T("Loc.Cancel");
        foreach (var a in apps)
        {
            var row = new LocationRow { Item = a };
            if (row.Movable)
            {
                row.Path = !AppHost.ScreenshotMode && Settings.Get("loc:" + a.Id) is { Length: > 0 } saved ? saved
                    : string.IsNullOrWhiteSpace(installRoot) ? string.Empty : InstallQueue.DefaultFolder(a, installRoot);
            }

            row.PropertyChanged += (_, _) => UpdateSpace();
            _rows.Add(row);
        }

        Rows.ItemsSource = _rows;
        UpdateSpace();
    }

    /// <summary>Item id → chosen folder, for apps that were given one.</summary>
    public Dictionary<string, string> Locations { get; } = [];

    public bool AskNextTime => AskAgain.IsChecked == true;

    private void UpdateSpace()
    {
        var parts = _rows.GroupBy(r => r.Drive).OrderBy(g => g.Key).Select(g =>
        {
            var need = g.Sum(r => r.Item.EstimatedDiskMb);
            var info = TryDrive(g.Key);
            var free = info is null ? Loc.T("Loc.NoDrive") : Loc.F("Loc.Free", ViewModels.MainViewModel.FormatMb(info.AvailableFreeSpace / 1048576.0));
            var warn = info is not null && info.AvailableFreeSpace / 1048576.0 < need ? " ⚠" : string.Empty;
            return $"{g.Key.TrimEnd('\\')} {Loc.F("Loc.Need", ViewModels.MainViewModel.FormatMb(need))}, {free}{warn}";
        });
        SpaceText.Text = string.Join("   ·   ", parts);
    }

    private static DriveInfo? TryDrive(string root)
    {
        try
        {
            var d = new DriveInfo(root);
            return d.IsReady ? d : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string? PickFolder(string start)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Loc.T("Loc.Title") };
        if (Directory.Exists(start))
        {
            dlg.InitialDirectory = start;
        }

        return dlg.ShowDialog() == true ? dlg.FolderName : null;
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LocationRow row }
            && PickFolder(row.Path.Length > 0 ? System.IO.Path.GetDirectoryName(row.Path) ?? row.Path : string.Empty) is { } dir)
        {
            // picking a parent such as D:\Games puts the app in D:\Games\Steam; picking the app's own folder keeps it
            row.Path = System.IO.Path.GetFileName(dir).Equals(InstallQueue.DefaultFolder(row.Item, "x")[2..], StringComparison.OrdinalIgnoreCase)
                ? dir
                : InstallQueue.DefaultFolder(row.Item, dir);
        }
    }

    private void All_Click(object sender, RoutedEventArgs e)
    {
        if (PickFolder(string.Empty) is { } dir)
        {
            foreach (var r in _rows.Where(r => r.Movable))
            {
                r.Path = InstallQueue.DefaultFolder(r.Item, dir);
            }
        }
    }

    private void DefaultAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rows.Where(r => r.Movable))
        {
            r.Path = string.Empty;
        }
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rows.Where(r => r.Movable))
        {
            var p = r.Path.Trim();
            if (p.Length > 0 && (!System.IO.Path.IsPathFullyQualified(p) || TryDrive(System.IO.Path.GetPathRoot(p)!) is null
                                 || p.IndexOfAny(System.IO.Path.GetInvalidPathChars()) >= 0))
            {
                MessageBox.Show(this, Loc.F("Loc.Invalid", r.Name, p), "SetupPack", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Settings.Save("loc:" + r.Item.Id, p);
            if (p.Length > 0)
            {
                Locations[r.Item.Id] = p;
            }
        }

        DialogResult = true;
    }
}
