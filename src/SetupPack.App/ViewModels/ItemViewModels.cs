using CommunityToolkit.Mvvm.ComponentModel;
using SetupPack.Core.Models;
using SetupPack.Installer;
using SetupPack.Performance;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

public partial class AppItemViewModel(AppItem item, bool installed) : ObservableObject
{
    public AppItem Item { get; } = item;

    public string Name => Item.Name;

    public string Category => Item.Category;

    public string Initials => string.Concat(Item.Name.Split(' ', '-').Select(w => w.FirstOrDefault(char.IsLetterOrDigit)).Where(c => c != default).Take(2)).ToUpperInvariant();

    private static readonly Dictionary<string, string> BrandColors = new()
    {
        ["steam"] = "#1B2838", ["epic"] = "#2A2A2A", ["riot"] = "#D13639", ["lol"] = "#C89B3C", ["discord"] = "#5865F2",
        ["eaapp"] = "#FF4747", ["ubisoft"] = "#0070FF", ["battlenet"] = "#148EFF", ["gog"] = "#86328A", ["xbox"] = "#107C10",
        ["minecraft"] = "#5B8731", ["chrome"] = "#1A73E8", ["spotify"] = "#1DB954", ["obs"] = "#302E31", ["7zip"] = "#3A3A3A",
        ["vlc"] = "#FF8800", ["telegram"] = "#229ED9", ["whatsapp"] = "#25D366",
        ["firefox"] = "#FF7139", ["brave"] = "#FB542B", ["operagx"] = "#EE2950", ["teamspeak"] = "#2580C3", ["notepadpp"] = "#4C9A2A",
        ["git"] = "#F05032", ["nodejs"] = "#5FA04E", ["python"] = "#3776AB", ["libreoffice"] = "#18A303", ["nvidiaapp"] = "#76B900",
        ["amdadrenalin"] = "#ED1C24", ["intelarc"] = "#0071C5", ["zoom"] = "#0B5CFF", ["vscode"] = "#007ACC", ["pwsh"] = "#2671BE",
        ["terminal"] = "#4D4D4D", ["java8"] = "#437291", ["java17"] = "#437291", ["java21"] = "#437291", ["dotnet8"] = "#512BD4",
        ["dotnet10"] = "#512BD4", ["edge"] = "#0C7BD3", ["opera"] = "#FF1B2D", ["vivaldi"] = "#EF3939", ["librewolf"] = "#00ACFF", ["tor"] = "#7D4698", ["sharex"] = "#2885F1", ["afterburner"] = "#E4002B",
    };

    public System.Windows.Media.Brush Brand { get; } = new System.Windows.Media.SolidColorBrush(
        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(
            IconStore.Get(item.Id) is null && IconStore.GetRaster(item.Id) is not null ? "#F1F4F9"
            : item.Id.StartsWith("vcredist", StringComparison.Ordinal) || item.Id is "directx" or "xna" ? "#5E5E5E"
            : BrandColors.GetValueOrDefault(item.Id, "#2563EB")));

    /// <summary>Vector brand logo (Simple Icons path, 24×24) or null when none is available.</summary>
    public System.Windows.Media.Geometry? Logo { get; } = IconStore.Get(item.Id);

    public bool HasLogo => Logo is not null;

    /// <summary>Bitmap logo (catalog/appicons) for apps without a vector logo.</summary>
    public System.Windows.Media.ImageSource? Raster { get; } = IconStore.GetRaster(item.Id);

    public bool HasRaster => Logo is null && Raster is not null;

    public bool NoLogo => Logo is null && Raster is null;

    public string TileInfo => IsInstalled ? Loc.T("Apps.Installed") : $"~{MainViewModel.FormatMb(Item.EstimatedDiskMb)}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TileInfo))]
    private bool _isInstalled = installed;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private InstallStatus _status = InstallStatus.Pending;

    [ObservableProperty]
    private double _percent;

    [ObservableProperty]
    private string _detail = string.Empty;

    public string StatusText => Status switch
    {
        InstallStatus.Downloading => Localized.Language == "en" ? "Downloading" : "İndiriliyor",
        InstallStatus.Installing => Localized.Language == "en" ? "Installing" : "Kuruluyor",
        InstallStatus.Completed => Localized.Language == "en" ? "Completed" : "Tamamlandı",
        InstallStatus.Skipped => Localized.Language == "en" ? "Skipped" : "Atlandı",
        InstallStatus.Failed => Localized.Language == "en" ? "Error" : "Hata",
        InstallStatus.Cancelled => Localized.Language == "en" ? "Cancelled" : "İptal edildi",
        InstallStatus.Pending when Detail.Contains('/') => Detail.Split('/')[Localized.Language == "en" ? 1 : 0].Trim(),
        _ => IsInstalled ? Loc.T("Apps.Installed") : Loc.T("Apps.Missing1"),
    };

    partial void OnStatusChanged(InstallStatus value) => OnPropertyChanged(nameof(StatusText));

    partial void OnDetailChanged(string value) => OnPropertyChanged(nameof(StatusText));

    partial void OnIsInstalledChanged(bool value) => OnPropertyChanged(nameof(StatusText));
}

public partial class BundleViewModel(AppBundle bundle) : ObservableObject
{
    public AppBundle Bundle { get; } = bundle;

    public string Name => Bundle.Name.Text;

    public string Description => Bundle.Description.Text;

    public string Icon => Bundle.Icon;

    public int Count => Bundle.Items.Count;
}

public partial class TweakViewModel(TweakDefinition def, string? incompatible) : ObservableObject
{
    public TweakDefinition Def { get; } = def;

    public string Name => Def.Name.Text;

    public string Description => Def.Description.Text;

    public string Category => Def.Category;

    public RiskLevel Risk => Def.Risk;

    public string RiskText => Loc.T("Risk." + Def.Risk);

    public string? Incompatible { get; } = incompatible;

    public bool IsCompatible => Incompatible is null;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private string _state = string.Empty;
}

public sealed record PreviewRow(string Tweak, string Target, string Current, string New, bool Already);

public sealed record FindingRow(string Text, string Evidence, double Confidence)
{
    public string ConfidenceText => $"%{Confidence * 100:0}";
}

public partial class SessionViewModel(GameSession s) : ObservableObject
{
    public GameSession Session { get; } = s;

    public string Game => Session.Game;

    public string When => Session.Start.ToString("dd.MM.yyyy HH:mm");

    public string Duration => $"{(int)Session.Duration.TotalHours}:{Session.Duration.Minutes:00}";

    public string Avg => $"{Session.Stats.AvgFps:0}";

    public string Low1 => $"{Session.Stats.Low1Fps:0}";

    public string Low01 => $"{Session.Stats.Low01Fps:0}";

    public int Stutters => Session.Stats.Stutters;

    public IReadOnlyList<double> FpsSeries => Session.Samples.Select(x => x.Fps).ToList();

    public List<FindingRow> Findings => Session.Findings.Select(f => new FindingRow(f.Text, f.Evidence, f.Confidence)).ToList();
}

public sealed record JournalRow(long Id, string When, string Tweak, string Target, string Before, string After, bool Reverted, string TweakId = "")
{
    public string StatusText => Reverted ? (Core.Models.Localized.Language == "en" ? "Reverted" : "Geri alındı") : (Core.Models.Localized.Language == "en" ? "Active" : "Aktif");
}

public sealed record KeyValueRow(string Key, string Value);

public sealed record WarningRow(string Severity, string Text, string? FixId = null)
{
    public bool CanFix => FixId is not null;
}

public sealed record ResultRow(string Status, string Title, string Detail, string Before, string After, string Kind);

public sealed record ResultGroup(string Title, List<ResultRow> Rows)
{
    public int Count => Rows.Count;
}
