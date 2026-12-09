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

        var window = new MainWindow();
        MainWindow = window;
        if (!AppHost.ScreenshotMode)
        {
            TrayNotifier.Init(
                () =>
                {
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
