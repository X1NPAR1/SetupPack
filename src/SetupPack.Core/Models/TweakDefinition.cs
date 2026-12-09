using System.Text.Json;
using SetupPack.Core.Abstractions;

namespace SetupPack.Core.Models;

public enum TweakActionType
{
    Registry,
    Service,
    PowerSetting,
    PowerPlan,
    Command,
    Dns,
    Display,
}

/// <summary>One atomic change. Which fields are used depends on <see cref="Type"/>.</summary>
public sealed record TweakAction
{
    public TweakActionType Type { get; init; }

    // Registry
    public string? Path { get; init; }

    public string? Name { get; init; }

    public JsonElement? Value { get; init; }

    public RegistryValueKind Kind { get; init; } = RegistryValueKind.DWord;

    /// <summary>When true the value is deleted instead of written.</summary>
    public bool Delete { get; init; }

    // Service
    public string? Service { get; init; }

    public ServiceStartMode StartMode { get; init; } = ServiceStartMode.Manual;

    // Power setting (powercfg subgroup/setting GUIDs or aliases)
    public string? Subgroup { get; init; }

    public string? Setting { get; init; }

    public int Ac { get; init; }

    public int Dc { get; init; }

    // Power plan: "ultimate", "high", "balanced" or a GUID
    public string? Plan { get; init; }

    // Command: run apply; revert is optional (null = not revertible, e.g. cleanup)
    public string? Apply { get; init; }

    public string? Revert { get; init; }

    public string? Verify { get; init; }

    /// <summary>Optional PowerShell expression; anything but "True" means the tweak does not apply to this hardware.</summary>
    public string? Check { get; init; }

    // DNS: "cloudflare" | "google" | "quad9" | comma-separated IPs
    public string? Servers { get; init; }

    public string ValueText => Value is { } v ? v.ValueKind == JsonValueKind.String ? v.GetString()! : v.GetRawText() : string.Empty;
}

public sealed record TweakDefinition
{
    public required string Id { get; init; }

    public required string Category { get; init; }

    public required Localized Name { get; init; }

    public required Localized Description { get; init; }

    public RiskLevel Risk { get; init; }

    /// <summary>Profiles that include this tweak: performance, balanced, quality, laptop.</summary>
    public IReadOnlyList<string> Profiles { get; init; } = [];

    public bool Expert { get; init; }

    public int MinBuild { get; init; }

    public int MaxBuild { get; init; } = int.MaxValue;

    public bool RequiresPro { get; init; }

    public bool DesktopOnly { get; init; }

    public bool LaptopOnly { get; init; }

    public bool NeedsReboot { get; init; }

    /// <summary>Evidence/reason, documented in docs/TWEAKS.md.</summary>
    public string? Source { get; init; }

    public IReadOnlyList<TweakAction> Actions { get; init; } = [];
}

public sealed record TweakProfile(string Id, Localized Name, Localized Description, string Icon);

public sealed record TweakCatalog(IReadOnlyList<TweakProfile> Profiles, IReadOnlyList<TweakDefinition> Tweaks)
{
    public static TweakCatalog Load(string path) =>
        JsonSerializer.Deserialize<TweakCatalog>(File.ReadAllText(path), AppCatalog.JsonOptions)
        ?? throw new InvalidDataException($"Empty catalog: {path}");

    public IEnumerable<TweakDefinition> ForProfile(string profile, bool expert) =>
        Tweaks.Where(t => t.Profiles.Contains(profile, StringComparer.OrdinalIgnoreCase) && (expert || !t.Expert));
}
