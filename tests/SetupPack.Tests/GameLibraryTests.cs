using FluentAssertions;
using SetupPack.Detection;

namespace SetupPack.Tests;

public sealed class GameLibraryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sp-games-" + Guid.NewGuid().ToString("N"));

    public GameLibraryTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Make(string rel, int bytes = 0)
    {
        var p = Path.Combine(_root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, new byte[bytes]);
        return p;
    }

    [Fact]
    public void Steam_reads_every_library_and_skips_tools()
    {
        var steam = Path.Combine(_root, "Steam");
        var lib2 = Path.Combine(_root, "Lib2");
        File.WriteAllText(Make(@"Steam\steamapps\libraryfolders.vdf"),
            $"\"libraryfolders\"\n{{\n\t\"0\"\n\t{{\n\t\t\"path\"\t\t\"{steam.Replace(@"\", @"\\")}\"\n\t}}\n\t\"1\"\n\t{{\n\t\t\"path\"\t\t\"{lib2.Replace(@"\", @"\\")}\"\n\t}}\n}}");
        File.WriteAllText(Make(@"Steam\steamapps\appmanifest_730.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"730\"\n\t\"name\"\t\t\"Counter-Strike 2\"\n\t\"installdir\"\t\t\"CS2\"\n\t\"SizeOnDisk\"\t\t\"1234\"\n}");
        File.WriteAllText(Make(@"Lib2\steamapps\appmanifest_228980.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"228980\"\n\t\"name\"\t\t\"Steamworks Common Redistributables\"\n\t\"installdir\"\t\t\"Steamworks Shared\"\n}");
        File.WriteAllText(Make(@"Lib2\steamapps\appmanifest_4000.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"4000\"\n\t\"name\"\t\t\"Garry's Mod\"\n\t\"installdir\"\t\t\"GarrysMod\"\n}");
        Make(@"Steam\steamapps\common\CS2\game\bin\win64\cs2.exe", 5000);
        Make(@"Steam\steamapps\common\CS2\unins000.exe", 90000);
        Make(@"Lib2\steamapps\common\Steamworks Shared\x.exe", 10);
        Make(@"Lib2\steamapps\common\GarrysMod\hl2.exe", 10);

        var games = GameLibrary.Steam(steam).ToList();
        games.Select(g => g.Name).Should().BeEquivalentTo("Counter-Strike 2", "Garry's Mod");
        var cs = games.Single(g => g.Name == "Counter-Strike 2");
        cs.Exe.Should().EndWith("cs2.exe", "uninstallers are never the game even when larger");
        cs.SizeBytes.Should().Be(1234);
    }

    [Fact]
    public void Epic_skips_dlc_and_non_games()
    {
        var dir = Path.Combine(_root, "GTAV");
        Make(@"GTAV\PlayGTAV.exe", 10);
        Make(@"UE\Engine\UE4Editor.exe", 10);
        var man = Path.Combine(_root, "Manifests");
        Directory.CreateDirectory(man);
        string Item(string name, string loc, string exe, string cat) =>
            $$"""{"DisplayName":"{{name}}","InstallLocation":"{{loc.Replace(@"\", @"\\")}}","LaunchExecutable":"{{exe}}","InstallSize":99,"AppCategories":["{{cat}}"]}""";
        File.WriteAllText(Path.Combine(man, "a.item"), Item("Grand Theft Auto V", dir, "PlayGTAV.exe", "games"));
        File.WriteAllText(Path.Combine(man, "b.item"), Item("GTA DLC", dir, "", "addons"));
        File.WriteAllText(Path.Combine(man, "c.item"), Item("Unreal Engine", Path.Combine(_root, "UE"), "Engine/UE4Editor.exe", "engines"));

        var games = GameLibrary.Epic(man).ToList();
        games.Should().ContainSingle();
        games[0].Exe.Should().Be(Path.Combine(dir, "PlayGTAV.exe"));
        games[0].SizeBytes.Should().Be(99);
    }

    [Fact]
    public void Riot_maps_known_products_to_their_game_exe()
    {
        var lol = Path.Combine(_root, "League of Legends");
        Make(@"League of Legends\Game\League of Legends.exe", 10);
        Make(@"League of Legends\LeagueClient.exe", 99999);
        File.WriteAllText(Make(@"Meta\league_of_legends.live\league_of_legends.live.product_settings.yaml"),
            $"auto_patching_enabled_by_player: false\nproduct_install_full_path: \"{lol.Replace('\\', '/')}\"\n");

        var g = GameLibrary.Riot(Path.Combine(_root, "Meta")).Single();
        g.Name.Should().Be("League of Legends");
        g.Exe.Should().EndWith(@"Game\League of Legends.exe");
    }

    [Fact]
    public void Real_machine_scan_does_not_throw()
    {
        var games = GameLibrary.Scan();
        games.Should().OnlyHaveUniqueItems(g => g.InstallDir.ToUpperInvariant());
        games.All(g => Directory.Exists(g.InstallDir)).Should().BeTrue("every listed game folder exists (an empty list is fine on a clean machine)");
    }
}
