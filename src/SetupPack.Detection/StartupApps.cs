using Microsoft.Win32;

namespace SetupPack.Detection;

public sealed record StartupEntry(string Name, string Command, string Source, string RunKey, string ApprovedKey, string ApprovedValue, bool Enabled)
{
    /// <summary>Executable path extracted from the command line (for icons).</summary>
    public string ExePath
    {
        get
        {
            var c = Command.Trim();
            if (c.StartsWith('"'))
            {
                var end = c.IndexOf('"', 1);
                return end > 1 ? c[1..end] : c.Trim('"');
            }

            var exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            return exe > 0 ? c[..(exe + 4)] : c;
        }
    }
}

/// <summary>
/// Lists start-up programs the same way Task Manager does: Run keys and Startup folders, with the
/// enabled/disabled state stored under Explorer\StartupApproved (first byte even = enabled, odd = disabled).
/// </summary>
public static class StartupApps
{
    public const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static List<StartupEntry> List()
    {
        var list = new List<StartupEntry>();
        AddRun(list, Registry.CurrentUser, "HKCU", RegistryView.Default, Run, "Run", "HKCU");
        AddRun(list, Registry.LocalMachine, "HKLM", RegistryView.Registry64, Run, "Run", "HKLM");
        AddRun(list, Registry.LocalMachine, "HKLM", RegistryView.Registry32, Run, "Run32", "HKLM (32-bit)");
        AddFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), "HKCU", "Startup");
        AddFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "HKLM", "Startup (all users)");
        return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Enabled unless the StartupApproved value exists and its first byte is odd.</summary>
    public static bool IsEnabled(byte[]? approved) => approved is not { Length: > 0 } || approved[0] % 2 == 0;

    public static string StateHex(bool enabled) => (enabled ? "02" : "03") + new string('0', 22);

    private static void AddRun(List<StartupEntry> list, RegistryKey baseKey, string hive, RegistryView view, string path, string approvedName, string source)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(baseKey == Registry.CurrentUser ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, view);
            using var key = root.OpenSubKey(path);
            if (key is null)
            {
                return;
            }

            using var approved = Registry.CurrentUser == baseKey
                ? Registry.CurrentUser.OpenSubKey(Approved + approvedName)
                : Registry.LocalMachine.OpenSubKey(Approved + approvedName);
            foreach (var name in key.GetValueNames().Where(n => n.Length > 0))
            {
                list.Add(new StartupEntry(name, key.GetValue(name)?.ToString() ?? string.Empty, source,
                    $@"{hive}\{path}", $@"{hive}\{Approved}{approvedName}", name, IsEnabled(approved?.GetValue(name) as byte[])));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
        }
    }

    private static void AddFolder(List<StartupEntry> list, string folder, string hive, string source)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        using var approved = (hive == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine).OpenSubKey(Approved + "StartupFolder");
        foreach (var f in Directory.GetFiles(folder).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
        {
            var file = Path.GetFileName(f);
            list.Add(new StartupEntry(Path.GetFileNameWithoutExtension(f), f, source, folder, $@"{hive}\{Approved}StartupFolder", file, IsEnabled(approved?.GetValue(file) as byte[])));
        }
    }
}
