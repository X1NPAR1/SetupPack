using System.Text.Json;

namespace SetupPack.Core.Models;

/// <summary>
/// Portable ".sppack" file: what to install and tweak on another PC. Importing only selects things;
/// nothing runs until the user starts it.
/// </summary>
public sealed record PackProfile
{
    public const int CurrentSchema = 1;

    public int Schema { get; init; } = CurrentSchema;

    public string CreatedBy { get; init; } = "SetupPack";

    public DateTime Created { get; init; } = DateTime.Now;

    public string Profile { get; init; } = "balanced";

    public bool Expert { get; init; }

    public string? InstallRoot { get; init; }

    public List<string> Apps { get; init; } = [];

    public List<string> Tweaks { get; init; } = [];

    /// <summary>Per-app profiles as raw JSON (kept opaque so Core does not depend on Tweaks).</summary>
    public List<JsonElement> AppProfiles { get; init; } = [];

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Options));

    public static PackProfile Load(string path)
    {
        var p = JsonSerializer.Deserialize<PackProfile>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Empty .sppack");
        if (p.Schema > CurrentSchema)
        {
            throw new InvalidDataException($"This .sppack needs a newer SetupPack (schema {p.Schema}).");
        }

        return p;
    }
}
