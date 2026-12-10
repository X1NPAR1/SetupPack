using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SetupPack.Detection;

public sealed record GameEntry(string Store, string Name, string InstallDir, string? Exe, long SizeBytes);

/// <summary>
/// Finds installed games from the launchers' own manifests: Steam (libraryfolders.vdf + appmanifest_*.acf),
/// Epic (*.item), GOG (registry), Riot (product_settings.yaml) and Battle.net (uninstall entries).
/// Every source is optional; a missing or broken launcher is skipped.
/// </summary>
public static partial class GameLibrary
{
    // Steam tools that are not games
    private static readonly HashSet<string> SteamTools = ["228980", "1070560", "1391110", "1628350", "1493710", "250820"];

    private static readonly string[] NotTheGame = ["unins", "crash", "redist", "setup", "vcredist", "dxsetup", "launcherpatcher", "report", "helper", "cef", "updater", "ue4prereq", "easyanticheat", "battleye"];

    public static List<GameEntry> Scan()
    {
        var all = new List<GameEntry>();
        void Try(Func<IEnumerable<GameEntry>> source)
        {
            try
            {
                all.AddRange(source());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or System.Security.SecurityException or FormatException)
            {
            }
        }

        Try(() => Steam(SteamRoot()));
        Try(() => Epic(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests")));
        Try(Gog);
        Try(() => Riot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games", "Metadata")));
        Try(BattleNet);
        return all.GroupBy(g => g.InstallDir.TrimEnd('\\', '/').ToUpperInvariant()).Select(g => g.First())
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static string? SteamRoot()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        return (k?.GetValue("SteamPath") as string)?.Replace('/', '\\');
    }

    public static IEnumerable<GameEntry> Steam(string? root)
    {
        if (root is null)
        {
            yield break;
        }

        var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        var libraries = File.Exists(vdf)
            ? VdfPath().Matches(File.ReadAllText(vdf)).Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).ToList()
            : [root];
        foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps))
            {
                continue;
            }

            foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                var text = File.ReadAllText(acf);
                var id = AcfValue(text, "appid");
                var name = AcfValue(text, "name");
                var dir = AcfValue(text, "installdir");
                if (id is null || name is null || dir is null || SteamTools.Contains(id) || name.StartsWith("Steamworks", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // half-written manifests carry a placeholder name; the folder name is the real title
                if (name.StartsWith("appid_", StringComparison.OrdinalIgnoreCase))
                {
                    name = dir;
                }

                var full = Path.Combine(apps, "common", dir);
                if (Directory.Exists(full))
                {
                    _ = long.TryParse(AcfValue(text, "SizeOnDisk"), out var size);
                    yield return new GameEntry("Steam", name, full, GuessExe(full), size);
                }
            }
        }
    }

    public static IEnumerable<GameEntry> Epic(string manifests)
    {
        if (!Directory.Exists(manifests))
        {
            yield break;
        }

        foreach (var item in Directory.EnumerateFiles(manifests, "*.item"))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(item));
            var r = doc.RootElement;
            string S(string p) => r.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
            var name = S("DisplayName");
            var dir = S("InstallLocation");
            var exe = S("LaunchExecutable");

            // DLCs have no launch executable; engines and tools are not games
            if (name.Length == 0 || exe.Length == 0 || !Directory.Exists(dir)
                || (r.TryGetProperty("AppCategories", out var cats) && cats.ValueKind == JsonValueKind.Array && !cats.EnumerateArray().Any(c => c.GetString() == "games")))
            {
                continue;
            }

            var size = r.TryGetProperty("InstallSize", out var s) && s.TryGetInt64(out var n) ? n : 0;
            var full = Path.Combine(dir, exe.Replace('/', '\\'));
            yield return new GameEntry("Epic", name, dir, File.Exists(full) ? full : GuessExe(dir), size);
        }
    }

    private static IEnumerable<GameEntry> Gog()
    {
        using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
        if (root is null)
        {
            yield break;
        }

        foreach (var id in root.GetSubKeyNames())
        {
            using var k = root.OpenSubKey(id);
            var name = k?.GetValue("gameName") as string;
            var dir = k?.GetValue("path") as string;
            var exe = k?.GetValue("exe") as string;
            if (name is not null && dir is not null && Directory.Exists(dir))
            {
                yield return new GameEntry("GOG", name, dir, File.Exists(exe) ? exe : GuessExe(dir), 0);
            }
        }
    }

    public static IEnumerable<GameEntry> Riot(string metadata)
    {
        if (!Directory.Exists(metadata))
        {
            yield break;
        }

        foreach (var yaml in Directory.EnumerateFiles(metadata, "*.live.product_settings.yaml", SearchOption.AllDirectories))
        {
            var m = RiotPath().Match(File.ReadAllText(yaml));
            if (!m.Success)
            {
                continue;
            }

            var dir = m.Groups[1].Value.Replace('/', '\\');
            if (!Directory.Exists(dir))
            {
                continue;
            }

            var product = Path.GetFileName(yaml).Split('.')[0];
            var (name, exe) = product switch
            {
                "league_of_legends" => ("League of Legends", @"Game\League of Legends.exe"),
                "valorant" => ("VALORANT", @"ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe"),
                "lion" => ("2XKO", null),
                "bacon" => ("Legends of Runeterra", null),
                _ => (product, null),
            };
            var full = exe is null ? null : Path.Combine(dir, exe);
            yield return new GameEntry("Riot", name, dir, full is not null && File.Exists(full) ? full : GuessExe(dir), 0);
        }
    }

    private static IEnumerable<GameEntry> BattleNet()
    {
        using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall");
        if (root is null)
        {
            yield break;
        }

        foreach (var sub in root.GetSubKeyNames())
        {
            using var k = root.OpenSubKey(sub);
            if (k?.GetValue("Publisher") is not "Blizzard Entertainment" || k.GetValue("DisplayName") is not string name
                || name.Contains("Battle.net", StringComparison.OrdinalIgnoreCase) || k.GetValue("InstallLocation") is not string dir || !Directory.Exists(dir))
            {
                continue;
            }

            yield return new GameEntry("Battle.net", name, dir, GuessExe(dir), 0);
        }
    }

    /// <summary>The largest executable in the folder (two levels deep) that is not an installer, launcher helper or anti-cheat.</summary>
    public static string? GuessExe(string dir)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true })
                .Where(f => !NotTheGame.Any(n => Path.GetFileName(f).Contains(n, StringComparison.OrdinalIgnoreCase)))
                .Select(f => new FileInfo(f)).OrderByDescending(f => f.Length).FirstOrDefault()?.FullName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? AcfValue(string text, string key)
    {
        var m = Regex.Match(text, $"\"{key}\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        return m.Success ? m.Groups[1].Value : null;
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex VdfPath();

    [GeneratedRegex("product_install_full_path:\\s*\"([^\"]+)\"")]
    private static partial Regex RiotPath();
}
