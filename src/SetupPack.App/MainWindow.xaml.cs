using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SetupPack.App.ViewModels;
using SetupPack.Performance;

namespace SetupPack.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Page))
            {
                Dispatcher.BeginInvoke(AnimatePage, DispatcherPriority.Loaded);
            }
        };
        Loaded += async (_, _) =>
        {
            await _vm.LoadAsync();
            if (App.ScreenshotDir is not null)
            {
                await CaptureAllAsync(App.ScreenshotDir);
                Application.Current.Shutdown();
            }
        };
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Keep running in the tray while FPS monitoring or an install is running, or when the user chose so.
        if (App.ScreenshotDir is null && !App.Exiting && (_vm.Monitoring || _vm.Progress.IsBusy || _vm.MinimizeToTray))
        {
            e.Cancel = true;
            Hide();
            TrayNotifier.Show("SetupPack", Loc.T("Perf.Monitor"));
        }

        base.OnClosing(e);
    }

    /// <summary>Fade + slide-up transition for the page that just became visible.</summary>
    private void AnimatePage()
    {
        if (App.ScreenshotDir is not null)
        {
            return;
        }

        foreach (var page in Pages.Children.OfType<FrameworkElement>().Where(p => p.IsVisible && p.Tag is null))
        {
            var t = new TranslateTransform(0, 14);
            page.RenderTransform = t;
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            page.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            t.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease });
        }
    }

    /// <summary>Renders every page to PNG (used for the README). No system changes are made in this mode.</summary>
    private async Task CaptureAllAsync(string dir)
    {
        Directory.CreateDirectory(dir);
        TrayNotifier.Render(Path.Combine(dir, $"{Loc.I.Language}-tray.png"));
        await _vm.RefreshGpuAsync();
        await _vm.LoadCrashesCommand.ExecuteAsync(null);
        var lang = Loc.I.Language;
        var demoBefore = DemoSession();
        var demoAfter = demoBefore with
        {
            Start = demoBefore.Start.AddDays(1),
            End = demoBefore.End.AddDays(1),
            Stats = demoBefore.Stats with { AvgFps = demoBefore.Stats.AvgFps * 1.11, Low1Fps = demoBefore.Stats.Low1Fps * 1.34, Low01Fps = demoBefore.Stats.Low01Fps * 1.3, Stutters = demoBefore.Stats.Stutters / 3 },
        };
        _vm.Sessions.Insert(0, new SessionViewModel(demoBefore));
        _vm.Sessions.Insert(0, new SessionViewModel(demoAfter));
        _vm.SelectedSession = _vm.Sessions[0];
        _vm.CompareBefore = _vm.Sessions[1];
        _vm.CompareAfter = _vm.Sessions[0];

        var demoApp = _vm.RunningApps.FirstOrDefault(r => r.Name.Contains("steam", StringComparison.OrdinalIgnoreCase)) ?? _vm.RunningApps.FirstOrDefault();
        if (demoApp is not null)
        {
            _vm.AddRunningCommand.Execute(demoApp);
        }

        await _vm.ScanCleanupCommand.ExecuteAsync(null);
        await _vm.BenchmarkDnsCommand.ExecuteAsync(null);
        await _vm.RunPingCommand.ExecuteAsync(null);
        await _vm.RunSpeedTestCommand.ExecuteAsync(null);
        await _vm.CheckBatteryCommand.ExecuteAsync(null);

        foreach (var page in new[] { "Dashboard", "System", "Apps", "Drivers", "Games", "Tools", "Optimize", "Performance", "Crashes", "Backup", "Settings" })
        {
            _vm.Page = page;
            if (page == "Optimize")
            {
                await _vm.PreviewTweaksCommand.ExecuteAsync(null);
            }

            await SaveAsync(Path.Combine(dir, $"{lang}-{page.ToLowerInvariant()}.png"));
        }

        // Fresh-install wizard, steps 1-3
        _vm.Page = "Dashboard";
        _vm.OpenFreshWizardCommand.Execute(null);
        foreach (var id in new[] { "steam", "discord", "brave", "spotify" })
        {
            var a = _vm.Apps.FirstOrDefault(x => x.Item.Id == id && !x.IsInstalled);
            if (a is not null)
            {
                a.IsSelected = true;
            }
        }

        for (var step = 1; step <= 3; step++)
        {
            await SaveAsync(Path.Combine(dir, $"{lang}-wizard{step}.png"));
            _vm.WizardNextCommand.Execute(null);
        }

        _vm.WizardCloseCommand.Execute(null);

        // Progress + results with a simulated installer (no system changes in screenshot mode).
        _vm.Installer = new SimulatedInstaller();
        foreach (var a in _vm.Apps.Where(a => !a.IsInstalled).Take(9))
        {
            a.IsSelected = true;
        }

        // per-app install locations dialog, with sample folders so no personal paths show
        var picked = _vm.Apps.Where(x => x.IsSelected && !x.IsInstalled).Select(x => x.Item).Take(6).ToList();
        var locDlg = new LocationDialog(picked, @"D:\Oyunlar") { Owner = this, ShowActivated = false };
        locDlg.Show();
        await SaveAsync(Path.Combine(dir, $"{lang}-locations.png"), locDlg);
        locDlg.Close();

        var run = _vm.RunAsync(install: true, tweaks: true);
        await Task.Delay(1900);
        await SaveAsync(Path.Combine(dir, $"{lang}-progress.png"));
        await run;
        _vm.Page = "Downloads";
        await SaveAsync(Path.Combine(dir, $"{lang}-downloads.png"));
        _vm.Page = "Results";
        await SaveAsync(Path.Combine(dir, $"{lang}-results.png"));
    }

    private async Task SaveAsync(string path, Window? window = null)
    {
        window ??= this;
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(350);
        window.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(window);
        var root = (FrameworkElement)window.Content;
        var bmp = new RenderTargetBitmap(
            (int)(root.ActualWidth * dpi.DpiScaleX), (int)(root.ActualHeight * dpi.DpiScaleY), 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen())
        {
            dc.DrawRectangle((Brush)FindResource("Bg"), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }

        bmp.Render(bg);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        await using var fs = File.Create(path);
        enc.Save(fs);
    }

    /// <summary>Synthetic session shown only in screenshot mode, clearly named "Demo Game".</summary>
    private static GameSession DemoSession()
    {
        var rnd = new Random(7);
        var samples = new List<MetricSample>();
        var frames = new List<double>();
        for (var i = 0; i < 300; i++)
        {
            var chromeSpike = i % 37 == 0;
            var fps = chromeSpike ? 55 + rnd.Next(15) : 160 + rnd.Next(25);
            frames.AddRange(Enumerable.Repeat(1000.0 / fps, fps / 10));
            samples.Add(new MetricSample(i, fps, 35, chromeSpike ? 97 : 70, chromeSpike ? 70 : 90, 70, 72, 4400, 60, 55, 10, chromeSpike, chromeSpike ? "chrome" : "Discord", chromeSpike ? 42 : 3));
        }

        var stats = FrameStats.From(frames);
        var ctx = new SessionContext("Demo Game", 165, false, false, false, false, 40);
        return new GameSession("Demo Game", DateTime.Now.AddHours(-2), DateTime.Now.AddMinutes(-5), stats, samples, Analyzer.Analyze(samples, stats, ctx));
    }
}
