using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using SetupPack.Core.Models;

namespace SetupPack.Tweaks;

public sealed record JavaInstall(string Home, string Version, string Vendor)
{
    public string Java => Path.Combine(Home, "bin", "java.exe");
}

/// <summary>
/// Tweaks with a value the user picks (Windows Update active hours, JAVA_HOME). They go through the tweak engine like every
/// other tweak, so each change is journaled and revertible; the id is fixed, so revert works whatever value was chosen.
/// </summary>
public static class SystemTweaks
{
    public const string ActiveHoursId = "wu.activehours";
    public const string JavaHomeId = "env.javahome";
    private const string UxSettings = @"HKLM\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
    private const string MachineEnv = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment";

    private static JsonElement Json(object v) => JsonSerializer.SerializeToElement(v);

    /// <summary>Windows Update will not restart the PC between <paramref name="start"/> and <paramref name="end"/> (hours, 0-23; max 18 h apart).</summary>
    public static TweakDefinition ActiveHours(int start, int end)
    {
        if (start is < 0 or > 23 || end is < 0 or > 23 || start == end || (end - start + 24) % 24 > 18)
        {
            throw new ArgumentOutOfRangeException(nameof(end), "Active hours must be 1-18 hours long.");
        }

        return new TweakDefinition
        {
            Id = ActiveHoursId,
            Category = "Update",
            Name = new Localized($"Windows Update etkin saatler: {start:00}:00–{end:00}:00", $"Windows Update active hours: {start:00}:00–{end:00}:00"),
            Description = new Localized("Bu saatlerde güncelleme için otomatik yeniden başlatma yapılmaz (oyun ortasında kapanmaz).", "No automatic update restarts during these hours (no reboot mid-game)."),
            Risk = RiskLevel.Low,
            Actions =
            [
                new TweakAction { Type = TweakActionType.Registry, Path = UxSettings, Name = "SmartActiveHoursState", Value = Json(0) },
                new TweakAction { Type = TweakActionType.Registry, Path = UxSettings, Name = "ActiveHoursStart", Value = Json(start) },
                new TweakAction { Type = TweakActionType.Registry, Path = UxSettings, Name = "ActiveHoursEnd", Value = Json(end) },
            ],
        };
    }

    /// <summary>
    /// Machine JAVA_HOME = <paramref name="home"/> and %JAVA_HOME%\bin first in the machine PATH. Other Java bin folders
    /// already in PATH are moved behind it, so "java" resolves to the chosen version.
    /// </summary>
    public static TweakDefinition JavaHome(string home, string currentMachinePath)
    {
        var parts = currentMachinePath.Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
        parts.RemoveAll(p => p.Equals(@"%JAVA_HOME%\bin", StringComparison.OrdinalIgnoreCase));
        parts.Insert(0, @"%JAVA_HOME%\bin");
        return new TweakDefinition
        {
            Id = JavaHomeId,
            Category = "Developer",
            Name = new Localized("JAVA_HOME: " + home, "JAVA_HOME: " + home),
            Description = new Localized("Seçilen Java sürümü JAVA_HOME olarak ayarlanır ve PATH'in başına eklenir.", "The chosen Java becomes JAVA_HOME and goes first in PATH."),
            Risk = RiskLevel.Low,
            Actions =
            [
                new TweakAction { Type = TweakActionType.Registry, Path = MachineEnv, Name = "JAVA_HOME", Value = Json(home.TrimEnd('\\')), Kind = Core.Abstractions.RegistryValueKind.String },
                new TweakAction { Type = TweakActionType.Registry, Path = MachineEnv, Name = "Path", Value = Json(string.Join(';', parts)), Kind = Core.Abstractions.RegistryValueKind.ExpandString },
            ],
        };
    }

    public const string VrrId = "display.vrr";
    private const string DxPrefs = @"HKCU\Software\Microsoft\DirectX\UserGpuPreferences";

    /// <summary>
    /// Windows "Optimizations for windowed games" + "Variable refresh rate" (DirectXUserGlobalSettings). The value is a
    /// "Key=Value;" list shared with other graphics options, so existing entries are kept and only these two are set.
    /// </summary>
    public static TweakDefinition Vrr(string? currentGlobalSettings, bool enable = true) => new()
    {
        Id = VrrId,
        Category = "Display",
        Name = new Localized("Değişken yenileme hızı (VRR) ve pencereli oyun iyileştirmesi", "Variable refresh rate (VRR) and windowed game optimizations"),
        Description = new Localized("G-SYNC/FreeSync monitörlerde VRR'yi DirectX 11/10 oyunlara da açar ve pencereli oyunlarda gecikmeyi düşürür.", "Extends VRR to DirectX 11/10 games on G-SYNC/FreeSync monitors and lowers latency in windowed games."),
        Risk = RiskLevel.Low,
        Actions =
        [
            new TweakAction
            {
                Type = TweakActionType.Registry, Path = DxPrefs, Name = "DirectXUserGlobalSettings", Kind = Core.Abstractions.RegistryValueKind.String,
                Value = Json(MergeDxSettings(currentGlobalSettings, ("VRROptimizeEnable", enable ? "1" : "0"), ("SwapEffectUpgradeEnable", enable ? "1" : "0"))),
            },
        ],
    };

    /// <summary>Sets keys in a "A=1;B=2;" string, keeping everything else in place.</summary>
    public static string MergeDxSettings(string? current, params (string Key, string Value)[] set)
    {
        var pairs = (current ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2)).Where(p => p.Length == 2).Select(p => (Key: p[0].Trim(), Value: p[1].Trim())).ToList();
        foreach (var (k, v) in set)
        {
            var i = pairs.FindIndex(p => p.Key.Equals(k, StringComparison.OrdinalIgnoreCase));
            if (i >= 0)
            {
                pairs[i] = (pairs[i].Key, v);
            }
            else
            {
                pairs.Add((k, v));
            }
        }

        return string.Concat(pairs.Select(p => $"{p.Key}={p.Value};"));
    }

    public static string? CurrentDxSettings()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences");
        return k?.GetValue("DirectXUserGlobalSettings") as string;
    }

    public static bool VrrEnabled() => CurrentDxSettings()?.Contains("VRROptimizeEnable=1", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Placeholders with the real ids so the journal can always revert them.</summary>
    public static IEnumerable<TweakDefinition> RevertDefinitions() => [ActiveHours(8, 23), JavaHome(@"C:\Java", string.Empty), Vrr(null)];

    public static (int Start, int End)? CurrentActiveHours()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings");
        return k?.GetValue("ActiveHoursStart") is int s && k.GetValue("ActiveHoursEnd") is int e ? (s, e) : null;
    }

    public static string MachinePath()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment");
        return k?.GetValue("Path", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? string.Empty;
    }

    public static string? CurrentJavaHome()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment");
        return k?.GetValue("JAVA_HOME") as string;
    }

    /// <summary>JDKs/JREs in the usual vendor folders, newest version first.</summary>
    public static List<JavaInstall> FindJava(IEnumerable<string>? roots = null)
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        roots ??= new[] { "Eclipse Adoptium", "Java", "Microsoft", "Zulu", "BellSoft", "Amazon Corretto", "Semeru", "OpenJDK" }.Select(v => Path.Combine(pf, v));
        var list = new List<JavaInstall>();
        foreach (var root in roots.Where(Directory.Exists))
        {
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                if (!File.Exists(Path.Combine(dir, "bin", "java.exe")))
                {
                    continue;
                }

                var release = Path.Combine(dir, "release");
                var lines = File.Exists(release) ? File.ReadAllLines(release) : [];
                string Field(string key) => lines.FirstOrDefault(l => l.StartsWith(key + "=", StringComparison.Ordinal))?[(key.Length + 1)..].Trim('"') ?? string.Empty;
                var version = Field("JAVA_VERSION");
                list.Add(new JavaInstall(dir, version.Length > 0 ? version : Path.GetFileName(dir), Field("IMPLEMENTOR") is { Length: > 0 } v ? v : Path.GetFileName(root)));
            }
        }

        return list.OrderByDescending(j => MajorVersion(j.Version)).ThenByDescending(j => j.Version, StringComparer.Ordinal).ToList();
    }

    /// <summary>"1.8.0_492" → 8, "21.0.11" → 21.</summary>
    public static int MajorVersion(string v)
    {
        var p = v.Split('.', '_', '+', '-');
        return int.TryParse(p[0], out var a) ? a == 1 && p.Length > 1 && int.TryParse(p[1], out var b) ? b : a : 0;
    }

    /// <summary>Tells running programs (Explorer, new terminals) that environment variables changed.</summary>
    public static void BroadcastEnvironmentChange() =>
        SendMessageTimeout(new IntPtr(0xFFFF), 0x001A, IntPtr.Zero, "Environment", 0x0002, 3000, out _);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
}
