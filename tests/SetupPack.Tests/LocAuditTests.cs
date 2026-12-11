using System.Text.RegularExpressions;
using FluentAssertions;

namespace SetupPack.Tests;

/// <summary>Every UI text key is defined in Loc.cs, and every key Loc.cs defines is used somewhere.</summary>
public partial class LocAuditTests
{
    // keys built at runtime ("Risk." + level), so they never appear literally
    private static readonly string[] DynamicPrefixes = ["Risk.", "Ub.desktop", "Ub.documents", "Ub.pictures", "Ub.videos", "Ub.music", "Ub.savedgames", "Hc.Step.", "Hc.disk", "Hc.dirty", "Hc.dism", "Hc.sfc"];

    private static string AppDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "SetupPack.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir!.FullName, "src", "SetupPack.App");
    }

    private static (HashSet<string> Defined, string Sources) Load()
    {
        var app = AppDir();
        var loc = File.ReadAllText(Path.Combine(app, "Loc.cs"));
        var defined = DefinedKey().Matches(loc).Select(m => m.Groups[1].Value).ToHashSet();
        var files = Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".xaml", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.EndsWith("Loc.cs", StringComparison.Ordinal));
        return (defined, string.Join('\n', files.Select(File.ReadAllText)));
    }

    [Fact]
    public void Every_used_key_is_defined()
    {
        var (defined, src) = Load();
        var used = XamlKey().Matches(src).Select(m => m.Groups[1].Value)
            .Concat(CodeKey().Matches(src).Select(m => m.Groups[1].Value)).ToHashSet();
        used.Where(k => !k.EndsWith('.')).Except(defined).Should().BeEmpty("a missing key shows its raw name in the UI");
    }

    [Fact]
    public void Every_defined_key_is_used()
    {
        var (defined, src) = Load();
        var unused = defined.Where(k => !DynamicPrefixes.Any(p => k.StartsWith(p, StringComparison.Ordinal))
                                        && !src.Contains($"\"{k}\"", StringComparison.Ordinal)
                                        && !src.Contains($"[{k}]", StringComparison.Ordinal));
        unused.Should().BeEmpty();
    }

    [Fact]
    public void Tray_menu_pages_exist_and_have_labels()
    {
        var app = AppDir();
        var (defined, _) = Load();
        var support = File.ReadAllText(Path.Combine(app, "Support.cs"));
        var xaml = File.ReadAllText(Path.Combine(app, "MainWindow.xaml"));
        var pages = TrayPages().Match(support).Groups[1].Value.Split(',').Select(p => p.Trim().Trim('"')).ToList();
        pages.Should().HaveCountGreaterThan(10);
        foreach (var p in pages)
        {
            defined.Should().Contain("Nav." + p);
            xaml.Should().Contain("ConverterParameter=" + p, $"tray item {p} must open a real page");
        }
    }

    [GeneratedRegex(@"string\[\] Pages = \[([^\]]+)\]")]
    private static partial Regex TrayPages();

    [GeneratedRegex("""\["([A-Za-z0-9.]+)"\] = \(""")]
    private static partial Regex DefinedKey();

    [GeneratedRegex(@"L\[([A-Za-z0-9.]+)\]")]
    private static partial Regex XamlKey();

    [GeneratedRegex(@"Loc\.[TF]\(""([A-Za-z0-9.]+)""")]
    private static partial Regex CodeKey();
}
