using Microsoft.Win32;

namespace SetupPack.Detection;

public sealed record InstalledProgram(string Name, string Version, string Publisher);

/// <summary>Reads installed programs from the 64/32-bit machine and per-user Uninstall keys.</summary>
public static class InstalledSoftware
{
    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public static List<InstalledProgram> List()
    {
        var result = new Dictionary<string, InstalledProgram>(StringComparer.OrdinalIgnoreCase);
        Collect(RegistryHive.LocalMachine, RegistryView.Registry64, result);
        Collect(RegistryHive.LocalMachine, RegistryView.Registry32, result);
        Collect(RegistryHive.CurrentUser, RegistryView.Registry64, result);
        CollectPackages(result);
        return result.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// MSIX / Store apps (NanaZip, WhatsApp, Xbox, …) have no Uninstall entry. Their package family name
    /// (e.g. "40174MouriNaruto.NanaZip_…") is listed so detection patterns still match.
    /// </summary>
    private static void CollectPackages(Dictionary<string, InstalledProgram> into)
    {
        const string Repo = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
        using var key = Registry.CurrentUser.OpenSubKey(Repo);
        if (key is null)
        {
            return;
        }

        foreach (var full in key.GetSubKeyNames())
        {
            var name = full.Split('_')[0];
            var dot = name.IndexOf('.', StringComparison.Ordinal);
            var friendly = dot > 0 ? name[(dot + 1)..] : name; // "40174MouriNaruto.NanaZip" -> "NanaZip"
            into.TryAdd($"pkg|{name}", new InstalledProgram(friendly, full.Split('_').ElementAtOrDefault(1) ?? string.Empty, "MSIX"));
            into.TryAdd($"pkgfull|{name}", new InstalledProgram(name, string.Empty, "MSIX"));
        }
    }

    private static void Collect(RegistryHive hive, RegistryView view, Dictionary<string, InstalledProgram> into)
    {
        using var root = RegistryKey.OpenBaseKey(hive, view);
        using var key = root.OpenSubKey(Uninstall);
        if (key is null)
        {
            return;
        }

        foreach (var sub in key.GetSubKeyNames())
        {
            using var k = key.OpenSubKey(sub);
            var name = k?.GetValue("DisplayName")?.ToString();
            // SystemComponent entries are kept: runtimes such as the .NET Desktop Runtime and the
            // VC++ minimum runtimes are registered that way and must still count as installed.
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var version = k!.GetValue("DisplayVersion")?.ToString() ?? string.Empty;
            into[$"{name}|{version}"] = new InstalledProgram(name.Trim(), version, k!.GetValue("Publisher")?.ToString() ?? string.Empty);
        }
    }
}
