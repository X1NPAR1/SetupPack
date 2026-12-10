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

    public static string ReportsDir
    {
        get
        {
            // keep the folder older versions created; otherwise name it in the UI language
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var tr = Path.Combine(docs, "SetupPack Raporları");
            return Directory.Exists(tr) || Core.Models.Localized.Language != "en" ? tr : Path.Combine(docs, "SetupPack Reports");
        }
    }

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
