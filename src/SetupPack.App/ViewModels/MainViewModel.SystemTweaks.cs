using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Core.Models;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

public sealed record JavaRow(JavaInstall Install, string Label);

/// <summary>Tools page: Windows Update active hours and JAVA_HOME, both journaled and revertible through the tweak engine.</summary>
public partial class MainViewModel
{
    public IReadOnlyList<string> Hours { get; } = Enumerable.Range(0, 24).Select(h => $"{h:00}:00").ToList();

    [ObservableProperty]
    private string _activeStart = "10:00";

    [ObservableProperty]
    private string _activeEnd = "02:00";

    [ObservableProperty]
    private string _activeHoursStatus = string.Empty;

    public ObservableCollection<JavaRow> JavaInstalls { get; } = [];

    [ObservableProperty]
    private JavaRow? _selectedJava;

    [ObservableProperty]
    private string _javaStatus = string.Empty;

    private void LoadSystemTweaks()
    {
        if (SystemTweaks.CurrentActiveHours() is { } h)
        {
            ActiveStart = Hours[h.Start];
            ActiveEnd = Hours[h.End];
            ActiveHoursStatus = Loc.F("Ah.Current", Hours[h.Start], Hours[h.End]);
        }

        JavaInstalls.Clear();
        foreach (var j in SystemTweaks.FindJava())
        {
            JavaInstalls.Add(new JavaRow(j, $"Java {SystemTweaks.MajorVersion(j.Version)} · {j.Vendor} ({j.Version})"));
        }

        var current = SystemTweaks.CurrentJavaHome()?.TrimEnd('\\');
        SelectedJava = JavaInstalls.FirstOrDefault(j => j.Install.Home.Equals(current, StringComparison.OrdinalIgnoreCase)) ?? JavaInstalls.FirstOrDefault();
        JavaStatus = current is null ? Loc.T("Jv.NotSet") : Loc.F("Jv.Current", current);
    }

    private async Task<bool> ApplyOneAsync(TweakDefinition t)
    {
        var r = await AppHost.CreateEngine().ApplyAsync(t, Machine, "tool-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        LoadBackups();
        return r.Outcome is TweakOutcome.Applied or TweakOutcome.AlreadyApplied;
    }

    [RelayCommand]
    private async Task ApplyActiveHoursAsync()
    {
        if (!RequireAdmin())
        {
            return;
        }

        int s = Hours.ToList().IndexOf(ActiveStart), e = Hours.ToList().IndexOf(ActiveEnd);
        var len = (e - s + 24) % 24;
        if (len is 0 or > 18)
        {
            ActiveHoursStatus = "✗ " + Loc.T("Ah.Range");
            return;
        }

        ActiveHoursStatus = await ApplyOneAsync(SystemTweaks.ActiveHours(s, e))
            ? "✓ " + Loc.F("Ah.Done", ActiveStart, ActiveEnd)
            : "✗ " + Loc.T("Ah.Failed");
    }

    [RelayCommand]
    private async Task RevertActiveHoursAsync()
    {
        if (!RequireAdmin())
        {
            return;
        }

        await AppHost.CreateEngine().RevertAsync(AllTweaks, SystemTweaks.ActiveHoursId);
        LoadBackups();
        LoadSystemTweaks();
        ActiveHoursStatus = "✓ " + Loc.T("Opt.Reverted") + (SystemTweaks.CurrentActiveHours() is { } h ? " · " + Loc.F("Ah.Current", Hours[h.Start], Hours[h.End]) : string.Empty);
    }

    [RelayCommand]
    private async Task ApplyJavaHomeAsync()
    {
        if (SelectedJava is null || !RequireAdmin())
        {
            return;
        }

        if (!await ApplyOneAsync(SystemTweaks.JavaHome(SelectedJava.Install.Home, SystemTweaks.MachinePath())))
        {
            JavaStatus = "✗ " + Loc.T("Ah.Failed");
            return;
        }

        SystemTweaks.BroadcastEnvironmentChange();
        var version = await JavaVersionAsync(SelectedJava.Install.Java);
        JavaStatus = "✓ " + Loc.F("Jv.Done", SelectedJava.Install.Home) + (version is null ? string.Empty : "\n" + version);
    }

    [RelayCommand]
    private async Task RevertJavaHomeAsync()
    {
        if (!RequireAdmin())
        {
            return;
        }

        await AppHost.CreateEngine().RevertAsync(AllTweaks, SystemTweaks.JavaHomeId);
        SystemTweaks.BroadcastEnvironmentChange();
        LoadBackups();
        LoadSystemTweaks();
        JavaStatus = "✓ " + Loc.T("Opt.Reverted") + " · " + JavaStatus;
    }

    /// <summary>First line of "java -version" from the chosen install: proof the selected Java runs.</summary>
    private static async Task<string?> JavaVersionAsync(string java)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(java, "-version") { RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true })!;
            var line = (await p.StandardError.ReadLineAsync())?.Trim();
            await p.WaitForExitAsync();
            return line;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
