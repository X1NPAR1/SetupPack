using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace SetupPack.App;

public partial class App : Application
{
    public static string? ScreenshotDir { get; private set; }

    /// <summary>Set by the tray "Exit" item so closing really quits instead of hiding.</summary>
    public static bool Exiting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Error("Unhandled UI exception", ex.Exception);
            MessageBox.Show(ex.Exception.Message + "\n\n" + Log.CurrentFile, "SetupPack", MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, ex) =>
        {
            Log.Error("Unobserved task exception", ex.Exception);
            ex.SetObserved();
        };
        Log.Prune();

        // Weekly maintenance from Task Scheduler: no UI, clean the safe categories, log, exit.
        if (Array.IndexOf(args, "--maintenance") >= 0)
        {
            RunMaintenance();
            Shutdown();
            return;
        }
        var shot = Array.IndexOf(args, "--screenshots");
        if (shot >= 0 && shot + 1 < args.Length)
        {
            ScreenshotDir = Path.GetFullPath(args[shot + 1]);
            AppHost.ScreenshotMode = true;
        }

        var lang = Settings.Get("lang") ?? (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "tr" : "en");
        if (Array.IndexOf(args, "--lang") is var li and >= 0 && li + 1 < args.Length)
        {
            lang = args[li + 1];
        }

        Loc.I.SetLanguage(lang);

        if (!AppHost.ScreenshotMode && !IsInstalledCopy() && Array.IndexOf(args, "--dev") < 0)
        {
            MessageBox.Show(
                "SetupPack kurulum (Setup) ile yüklenmelidir. Lütfen SetupPack-Setup.exe dosyasını çalıştırın.\n\nSetupPack must be installed with SetupPack-Setup.exe.",
                "SetupPack", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        // Already running (possibly elevated): bring it forward instead of asking UAC again.
        if (!AppHost.ScreenshotMode && SingleInstance.IsRunning())
        {
            SingleInstance.SignalExisting();
            Shutdown();
            return;
        }

        if (!AppHost.IsAdmin && !AppHost.ScreenshotMode && Array.IndexOf(args, "--no-elevate") < 0)
        {
            try
            {
                Process.Start(new ProcessStartInfo(Environment.ProcessPath!, string.Join(' ', args)) { UseShellExecute = true, Verb = "runas" });
                Shutdown();
                return;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // UAC declined: continue in read-only mode; the sidebar shows a banner.
            }
        }

        // Single instance (taken after elevation so the relaunched admin copy is the owner).
        if (!AppHost.ScreenshotMode && !SingleInstance.TryAcquire())
        {
            SingleInstance.SignalExisting();
            Shutdown();
            return;
        }

        Log.Info($"Started v{typeof(App).Assembly.GetName().Version} admin={AppHost.IsAdmin}");
        var window = new MainWindow();
        MainWindow = window;
        SingleInstance.ListenForShow(() => Dispatcher.Invoke(() =>
        {
            window.Show();
            window.WindowState = WindowState.Normal;
            window.Activate();
        }));
        if (!AppHost.ScreenshotMode)
        {
            TrayNotifier.Init(
                page =>
                {
                    if (page is not null && window.DataContext is ViewModels.MainViewModel vm)
                    {
                        vm.Page = page;
                    }

                    window.Show();
                    window.WindowState = WindowState.Normal;
                    window.Activate();
                },
                () =>
                {
                    Exiting = true;
                    Shutdown();
                });
        }

        if (Array.IndexOf(args, "--tray") < 0)
        {
            window.Show();
        }
        else
        {
            window.Hide();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        TrayNotifier.Dispose();
        base.OnExit(e);
    }

    /// <summary>Categories the unattended weekly run may clean (no browsers, no Recycle Bin).</summary>
    public static readonly string[] MaintenanceTargets = ["temp.user", "temp.windows", "wu.cache", "thumbs", "dumps", "shader.dx"];

    private static void RunMaintenance()
    {
        long freed = 0;
        foreach (var t in SetupPack.Tweaks.Cleaner.Targets.Where(t => MaintenanceTargets.Contains(t.Id)))
        {
            var r = SetupPack.Tweaks.Cleaner.Clean(t);
            freed += r.FreedBytes;
            Log.Info($"Maintenance clean {t.Id}: freed {r.FreedBytes} deleted {r.Deleted} skipped {r.Skipped}");
        }

        Log.Info($"Maintenance done: freed {freed / 1048576.0:0.0} MB");
    }

    /// <summary>Setup writes HKLM\SOFTWARE\SetupPack\InstallPath; the app only runs from that folder.</summary>
    private static bool IsInstalledCopy()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\SetupPack");
        var path = key?.GetValue("InstallPath") as string;
        return path is not null && string.Equals(
            Path.GetFullPath(path).TrimEnd('\\'),
            Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\'),
            StringComparison.OrdinalIgnoreCase);
    }
}
