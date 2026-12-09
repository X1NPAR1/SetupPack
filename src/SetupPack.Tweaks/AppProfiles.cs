using System.Text.Json;
using SetupPack.Core.Abstractions;
using SetupPack.Core.Models;

namespace SetupPack.Tweaks;

/// <summary>Per-application performance options chosen by the user for one executable.</summary>
public sealed record AppProfile
{
    public required string ExePath { get; init; }

    public string Name => Path.GetFileNameWithoutExtension(ExePath);

    /// <summary>Windows graphics setting: run on the high-performance (discrete) GPU.</summary>
    public bool GpuHighPerformance { get; init; } = true;

    /// <summary>Compatibility flag DISABLEDXMAXIMIZEDWINDOWEDMODE.</summary>
    public bool DisableFullscreenOptimizations { get; init; } = true;

    /// <summary>IFEO PerfOptions: Windows starts the process with High CPU and I/O priority every time.</summary>
    public bool HighPriority { get; init; } = true;

    /// <summary>QoS policy marking the app's packets DSCP 46 (expedited forwarding).</summary>
    public bool NetworkPriority { get; init; }

    /// <summary>Exclude the app folder from Defender real-time scanning (security trade-off).</summary>
    public bool DefenderExclusion { get; init; }

    public bool RunAsAdmin { get; init; }

    /// <summary>Compatibility flag HIGHDPIAWARE (application handles DPI scaling).</summary>
    public bool DpiOverride { get; init; }

    public string IdPrefix => "app:" + ExePath.ToLowerInvariant() + ":";
}

/// <summary>Turns an <see cref="AppProfile"/> into journaled, revertible tweak definitions.</summary>
public static class AppProfileTweaks
{
    private const string GpuKey = @"HKCU\Software\Microsoft\DirectX\UserGpuPreferences";
    private const string LayersKey = @"HKCU\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
    private const string Ifeo = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\";

    public static List<TweakDefinition> Build(AppProfile p)
    {
        var list = new List<TweakDefinition>();
        var exeName = Path.GetFileName(p.ExePath);
        var folder = Path.GetDirectoryName(p.ExePath) ?? p.ExePath;

        if (p.GpuHighPerformance)
        {
            list.Add(Def(p, "gpu", "Yüksek performanslı GPU", "High-performance GPU", RiskLevel.Low,
                Reg(GpuKey, p.ExePath, "GpuPreference=2;", RegistryValueKind.String)));
        }

        var flags = new List<string>();
        if (p.DisableFullscreenOptimizations)
        {
            flags.Add("DISABLEDXMAXIMIZEDWINDOWEDMODE");
        }

        if (p.RunAsAdmin)
        {
            flags.Add("RUNASADMIN");
        }

        if (p.DpiOverride)
        {
            flags.Add("HIGHDPIAWARE");
        }

        if (flags.Count > 0)
        {
            list.Add(Def(p, "compat", "Uyumluluk: " + string.Join(", ", flags), "Compatibility: " + string.Join(", ", flags), RiskLevel.Low,
                Reg(LayersKey, p.ExePath, "~ " + string.Join(" ", flags), RegistryValueKind.String)));
        }

        if (p.HighPriority)
        {
            list.Add(Def(p, "priority", "Kalıcı yüksek CPU ve G/Ç önceliği", "Persistent high CPU and I/O priority", RiskLevel.Medium,
                Reg(Ifeo + exeName + @"\PerfOptions", "CpuPriorityClass", 3, RegistryValueKind.DWord),
                Reg(Ifeo + exeName + @"\PerfOptions", "IoPriority", 3, RegistryValueKind.DWord)));
        }

        if (p.NetworkPriority)
        {
            var name = Ps("SetupPack-" + p.Name);
            list.Add(Def(p, "qos", "Ağ önceliği (QoS DSCP 46)", "Network priority (QoS DSCP 46)", RiskLevel.Low, new TweakAction
            {
                Type = TweakActionType.Command,
                Apply = $"New-NetQosPolicy -Name {name} -AppPathNameMatchCondition {Ps(exeName)} -DSCPAction 46 -NetworkProfile All -PolicyStore ActiveStore -EA SilentlyContinue | Out-Null; New-NetQosPolicy -Name {name} -AppPathNameMatchCondition {Ps(exeName)} -DSCPAction 46 -NetworkProfile All -EA SilentlyContinue | Out-Null",
                Revert = $"Remove-NetQosPolicy -Name {name} -Confirm:$false -EA SilentlyContinue",
                Verify = $"[bool](Get-NetQosPolicy -Name {name} -EA SilentlyContinue)",
            }));
        }

        if (p.DefenderExclusion)
        {
            list.Add(Def(p, "defender", "Defender taramasından hariç tut", "Exclude from Defender scanning", RiskLevel.Medium, new TweakAction
            {
                Type = TweakActionType.Command,
                Apply = $"Add-MpPreference -ExclusionPath {Ps(folder)}",
                Revert = $"Remove-MpPreference -ExclusionPath {Ps(folder)}",
                Verify = $"[bool]((Get-MpPreference).ExclusionPath -contains {Ps(folder)})",
            }));
        }

        return list;
    }

    public static string Ps(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";

    public static List<AppProfile> Load(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<List<AppProfile>>(File.ReadAllText(file)) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static void Save(string file, IEnumerable<AppProfile> profiles)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(profiles.ToList(), new JsonSerializerOptions { WriteIndented = true }));
    }

    private static TweakDefinition Def(AppProfile p, string key, string tr, string en, RiskLevel risk, params TweakAction[] actions) => new()
    {
        Id = p.IdPrefix + key,
        Category = "App",
        Name = new Localized($"{p.Name}: {tr}", $"{p.Name}: {en}"),
        Description = new Localized(tr, en),
        Risk = risk,
        Actions = actions,
    };

    private static TweakAction Reg(string path, string name, object value, RegistryValueKind kind) => new()
    {
        Type = TweakActionType.Registry,
        Path = path,
        Name = name,
        Value = JsonSerializer.SerializeToElement(value),
        Kind = kind,
    };
}
