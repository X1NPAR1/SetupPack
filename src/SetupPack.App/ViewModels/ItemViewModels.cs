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

    [ObservableProperty]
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
        _ => IsInstalled ? Loc.T("Apps.Installed") : Loc.T("Apps.Missing1"),
    };

    partial void OnStatusChanged(InstallStatus value) => OnPropertyChanged(nameof(StatusText));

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

public sealed record JournalRow(long Id, string When, string Tweak, string Target, string Before, string After, bool Reverted)
{
    public string StatusText => Reverted ? (Core.Models.Localized.Language == "en" ? "Reverted" : "Geri alındı") : (Core.Models.Localized.Language == "en" ? "Active" : "Aktif");
}

public sealed record KeyValueRow(string Key, string Value);

public sealed record WarningRow(string Severity, string Text);

public sealed record ResultRow(string Status, string Title, string Detail, string Before, string After, string Kind);

public sealed record ResultGroup(string Title, List<ResultRow> Rows)
{
    public int Count => Rows.Count;
}
