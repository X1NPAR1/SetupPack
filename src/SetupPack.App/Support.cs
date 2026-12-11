using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using SetupPack.Installer;

namespace SetupPack.App;

/// <summary>Brand logos from catalog/icons.json (Simple Icons, CC0), parsed once into frozen geometries.</summary>
public static class IconStore
{
    private static readonly Lazy<Dictionary<string, Geometry>> Icons = new(Load);

    public static Geometry? Get(string appId) => Icons.Value.GetValueOrDefault(appId);

    private static readonly Dictionary<string, ImageSource?> Rasters = [];

    public static ImageSource? GetRaster(string appId)
    {
        if (Rasters.TryGetValue(appId, out var cached))
        {
            return cached;
        }

        ImageSource? img = null;
        foreach (var ext in new[] { "png", "ico", "jpg" })
        {
            var f = Path.Combine(AppContext.BaseDirectory, "catalog", "appicons", $"{appId}.{ext}");
            if (!File.Exists(f))
            {
                continue;
            }

            try
            {
                var bmp = new System.Windows.Media.Imaging.BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(f);
                bmp.EndInit();
                bmp.Freeze();
                img = bmp;
                break;
            }
            catch (Exception ex) when (ex is NotSupportedException or IOException or FileFormatException)
            {
            }
        }

        Rasters[appId] = img;
        return img;
    }

    private static Dictionary<string, Geometry> Load()
    {
        var result = new Dictionary<string, Geometry>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var file = Path.Combine(Path.GetDirectoryName(AppHost.Apps.GetType().Assembly.Location) ?? AppContext.BaseDirectory, "catalog", "icons.json");
            if (!File.Exists(file))
            {
                file = Path.Combine(AppContext.BaseDirectory, "catalog", "icons.json");
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var p in doc.RootElement.GetProperty("icons").EnumerateObject())
            {
                var g = Geometry.Parse(p.Value.GetString()!);
                g.Freeze();
                result[p.Name] = g;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or FormatException or KeyNotFoundException)
        {
            // logos are cosmetic; initials are shown instead
        }

        return result;
    }
}

/// <summary>Last system scan, so the app opens instantly; refreshed in the background.</summary>
public static class ScanCache
{
    public sealed record Entry(DateTime Time, SetupPack.Detection.SystemReport Report, List<string> Installed);

    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SetupPack", "scan-cache.json");

    /// <summary>Caches older than this are ignored and a blocking scan runs instead.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    public static Entry? Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }

            var e = JsonSerializer.Deserialize<Entry>(File.ReadAllText(FilePath));
            return e is not null && DateTime.Now - e.Time < MaxAge && e.Report?.Os is not null ? e : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    public static void Save(SetupPack.Detection.SystemReport report, IEnumerable<string> installed)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(new Entry(DateTime.Now, report, installed.ToList())));
        }
        catch (IOException)
        {
        }
    }
}

/// <summary>Fire-and-forget with an observer: any exception is logged instead of being lost.</summary>
public static class Bg
{
    public static async void Fire(Task task, string what)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Error("Background task failed: " + what, ex);
        }
    }
}

/// <summary>User-facing error popups; silent (log only) in screenshot mode.</summary>
public static class Ui
{
    public static void Error(string message, Exception? ex = null)
    {
        Log.Error(message, ex);
        if (!AppHost.ScreenshotMode)
        {
            MessageBox.Show(message, "SetupPack", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

/// <summary>Per-user settings in %APPDATA%\SetupPack\settings.json.</summary>
public static class Settings
{
    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SetupPack", "settings.json");

    public static string? Get(string key)
    {
        try
        {
            return File.Exists(FilePath) && JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) is { } d && d.TryGetValue(key, out var v) ? v : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static void Save(string key, string value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var d = File.Exists(FilePath) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? [] : [];
        d[key] = value;
        File.WriteAllText(FilePath, JsonSerializer.Serialize(d));
    }
}

/// <summary>System-tray icon with a balloon for session summaries.</summary>
public static class TrayNotifier
{
    private static System.Windows.Forms.NotifyIcon? _icon;

    public const string RepoUrl = "https://github.com/X1NPAR1/SetupPack";

    /// <summary>Pages reachable from the tray menu, in top-bar order.</summary>
    public static readonly string[] Pages = ["Dashboard", "Apps", "Downloads", "Drivers", "Optimize", "Games", "Performance", "Tools", "System", "Crashes", "Backup", "Results", "Settings"];

    /// <param name="open">Shows the window on the given page (null keeps the current page).</param>
    public static void Init(Action<string?> open, Action exit)
    {
        var menu = new System.Windows.Forms.ContextMenuStrip { ShowImageMargin = false, Font = new System.Drawing.Font("Segoe UI", 9.5f) };
        _icon = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "SetupPack",
            Visible = true,
            ContextMenuStrip = menu,
        };

        // labels are rebuilt on every open so a language change shows up without restarting
        menu.Opening += (_, _) => Fill(menu, open, exit);
        menu.Items.Add("SetupPack"); // a menu with no items never raises Opening
        _icon.DoubleClick += (_, _) => open(null);
    }

    /// <summary>Screenshot mode: draws the tray menu to a PNG.</summary>
    public static void Render(string path)
    {
        using var menu = new System.Windows.Forms.ContextMenuStrip { ShowImageMargin = false, Font = new System.Drawing.Font("Segoe UI", 9.5f) };
        Fill(menu, _ => { }, () => { });
        var size = menu.GetPreferredSize(System.Drawing.Size.Empty);
        menu.Size = size;
        using var bmp = new System.Drawing.Bitmap(size.Width, size.Height);
        menu.DrawToBitmap(bmp, new System.Drawing.Rectangle(System.Drawing.Point.Empty, size));
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static void Fill(System.Windows.Forms.ContextMenuStrip menu, Action<string?> open, Action exit)
    {
        {
            menu.Items.Clear();
            var head = menu.Items.Add(Loc.T("Tray.Open"), null, (_, _) => open(null));
            head.Font = new System.Drawing.Font(menu.Font, System.Drawing.FontStyle.Bold);
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            foreach (var page in Pages)
            {
                menu.Items.Add(Loc.T("Nav." + page), null, (_, _) => open(page));
            }

            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add(Loc.T("Tray.GitHub"), null, (_, _) => OpenUrl(RepoUrl));
            menu.Items.Add(Loc.T("Tray.Releases"), null, (_, _) => OpenUrl(RepoUrl + "/releases"));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add(Loc.T("Tray.Exit"), null, (_, _) => exit());
        }
    }

    public static void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("Could not open " + url, ex);
        }
    }

    public static void Show(string title, string text) => _icon?.ShowBalloonTip(8000, title, text, System.Windows.Forms.ToolTipIcon.Info);

    public static void Dispose() => _icon?.Dispose();
}

/// <summary>Simulated installer used only in screenshot mode to render the progress UI without touching the system.</summary>
public sealed class SimulatedInstaller : IPackageInstaller
{
    public async Task<WingetResult> InstallAsync(string wingetId, string? extraArgs, Action<double, double>? progress, CancellationToken ct)
    {
        const double total = 40;
        for (var mb = 0.0; mb <= total; mb += 4)
        {
            progress?.Invoke(mb, total);
            await Task.Delay(60, ct);
        }

        return new WingetResult(WingetOutcome.Installed, 0, string.Empty);
    }
}

public sealed class BoolToVisibility : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var b = value switch { bool x => x, int i => i > 0, string s => s.Length > 0, null => false, _ => true };
        return b ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class EqualsToVisibility : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class EqualsToBool : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? parameter : Binding.DoNothing;
}

/// <summary>Visible when an int lies in the "from-to" range given as parameter (wizard steps).</summary>
public sealed class StepVisibility : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var parts = (parameter?.ToString() ?? "0-0").Split('-');
        var v = value is int i ? i : 0;
        return v >= int.Parse(parts[0], CultureInfo.InvariantCulture) && v <= int.Parse(parts[1], CultureInfo.InvariantCulture) ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Bytes (long) to "1.2 GB" / "350 MB".</summary>
public sealed class BytesText : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is long b ? SetupPack.App.ViewModels.MainViewModel.FormatMb(b / 1048576.0) : string.Empty;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class NotBool : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}

/// <summary>Visible while 0 &lt; percent &lt; 100.</summary>
public sealed class PercentVisibility : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double d && d > 0 && d < 100 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>True when both bound values are equal strings (radio button selection from a list).</summary>
public sealed class MatchConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length == 2 && string.Equals(values[0]?.ToString(), values[1]?.ToString(), StringComparison.Ordinal);

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Maps a status/risk/severity token to a brush key from Theme.xaml.</summary>
public sealed class StatusBrush : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var s = value?.ToString() ?? string.Empty;
        var key = s switch
        {
            "Low" or "Info" or "Completed" or "✓" or "✓=" => "Ok",
            "Medium" or "Warning" or "↷" or "Skipped" or "Downloading" or "Installing" => "Warn",
            "High" or "Critical" or "✗" or "Failed" => "Err",
            _ when s.StartsWith('✓') => "Ok",
            _ => "Muted",
        };
        if (parameter as string == "soft")
        {
            key = key == "Muted" ? "CardHover" : key + "Soft";
        }

        return Application.Current.FindResource(key) as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Converts a percent (0-100) and an available width into a pixel width.</summary>
public sealed class PercentWidth : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length == 2 && values[0] is double p && values[1] is double w ? Math.Max(0, w * Math.Clamp(p, 0, 100) / 100) : 0.0;

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Turns a FPS series into a polyline for a small chart (width 600, height 140).</summary>
public sealed class SeriesToPoints : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var pts = new PointCollection();
        if (value is IReadOnlyList<double> s && s.Count > 1)
        {
            var max = Math.Max(1, s.Max() * 1.1);
            for (var i = 0; i < s.Count; i++)
            {
                pts.Add(new Point(i * 600.0 / (s.Count - 1), 140 - (s[i] / max * 140)));
            }
        }

        return pts;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
