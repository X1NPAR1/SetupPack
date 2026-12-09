using System.Text.Json;
using System.Text.Json.Serialization;

namespace SetupPack.Core.Models;

public sealed record AppItem
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Category { get; init; }

    public required string WingetId { get; init; }

    /// <summary>Regex matched against installed program display names to detect an existing install.</summary>
    public string? Detect { get; init; }

    /// <summary>
    /// File or folder whose existence means "installed" (environment variables expanded, a trailing
    /// "name.*" segment matches any child folder). Used for runtimes that hide their Uninstall entry.
    /// </summary>
    public string? DetectFile { get; init; }

    public Localized? Description { get; init; }

    public string? Homepage { get; init; }

    /// <summary>Approximate download size used for progress weighting and ETA before the real size is known.</summary>
    public double SizeMb { get; init; } = 50;

    /// <summary>Approximate size on disk after install; falls back to 2.5× the download.</summary>
    public double? DiskMb { get; init; }

    public double EstimatedDiskMb => DiskMb ?? SizeMb * 2.5;

    /// <summary>Shown as a big tile in the "Popular" section.</summary>
    public bool Popular { get; init; }

    public bool Recommended { get; init; }

    /// <summary>Runtimes are checked by the "missing components" scan.</summary>
    public bool IsRuntime { get; init; }

    public IReadOnlyList<string> DependsOn { get; init; } = [];

    public int MinBuild { get; init; }

    /// <summary>Extra winget arguments, e.g. "--override ...".</summary>
    public string? ExtraArgs { get; init; }

    /// <summary>Optional environment setup after install, e.g. JAVA_HOME.</summary>
    public string? SetsJavaHome { get; init; }
}

public sealed record AppBundle(string Id, Localized Name, Localized Description, IReadOnlyList<string> Items, string Icon = "");

public sealed record AppCatalog(IReadOnlyList<AppItem> Apps, IReadOnlyList<AppBundle> Bundles)
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppCatalog Load(string path) =>
        JsonSerializer.Deserialize<AppCatalog>(File.ReadAllText(path), JsonOptions)
        ?? throw new InvalidDataException($"Empty catalog: {path}");

    public AppItem? Find(string id) => Apps.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}
