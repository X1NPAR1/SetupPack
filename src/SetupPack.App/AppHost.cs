using System.IO;
using System.Security.Principal;
using SetupPack.Backup;
using SetupPack.Core.Models;
using SetupPack.Core.Platform;
using SetupPack.Installer;
using SetupPack.Tweaks;

namespace SetupPack.App;

/// <summary>Composition root: the single place where platform services are created.</summary>
public static class AppHost
{
    public static WindowsRegistry Registry { get; } = new();

    public static WindowsServiceController Services { get; } = new();

    public static ProcessRunner Runner { get; } = new();

    public static WingetClient Winget { get; } = new(Runner);

    public static BackupService Backup { get; } = new(Runner, Registry);

    public static string BaseDir => AppContext.BaseDirectory;

    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SetupPack");

    public static string ReportsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SetupPack Raporları");

    public static AppCatalog Apps { get; } = AppCatalog.Load(FindCatalog("apps.json"));

    public static TweakCatalog Tweaks { get; } = TweakCatalog.Load(FindCatalog("tweaks.json"));

    public static bool IsAdmin { get; } = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    public static bool ScreenshotMode { get; set; }

    private static ChangeJournal? _journal;

    public static ChangeJournal Journal => _journal ??= new ChangeJournal(ChangeJournal.DefaultPath);

    public static TweakEngine CreateEngine() => new(Journal, Registry, Services, Runner, new SetupPack.Detection.WindowsDisplay());

    private static string FindCatalog(string name)
    {
        var dir = new DirectoryInfo(BaseDir);
        while (dir is not null)
        {
            var p = Path.Combine(dir.FullName, "catalog", name);
            if (File.Exists(p))
            {
                return p;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException(name);
    }
}
