using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Core.Models;
using SetupPack.Detection;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

public sealed record CrashRow(string When, string Title, string Code, string What, string Cause, string Extra, string Severity, string Glyph);

public sealed record HealthRow(string Name, string Detail, string Status, string Icon);

/// <summary>Crashes page: blue screens and unexpected shutdowns with plain explanations, plus a read-only general check.</summary>
public partial class MainViewModel
{
    public ObservableCollection<CrashRow> CrashRows { get; } = [];

    public ObservableCollection<HealthRow> HealthRows { get; } = [];

    [ObservableProperty]
    private string _crashSummary = "…";

    [ObservableProperty]
    private string _crashAdvice = string.Empty;

    [ObservableProperty]
    private bool _healthBusy;

    [ObservableProperty]
    private string _healthStatus = string.Empty;

    private static readonly uint[] MemoryCodes = [0x1A, 0x50, 0x154, 0x139];

    [RelayCommand]
    private async Task LoadCrashesAsync()
    {
        var crashes = await Task.Run(() => CrashHistory.Read());
        var en = Localized.Language == "en";
        CrashRows.Clear();
        foreach (var c in crashes)
        {
            var i = c.Info;
            var bsod = c.Kind == CrashKind.BlueScreen;
            var extra = bsod ? $"{c.Parameters}" + (c.DumpPath is null ? string.Empty : $"\n{c.DumpPath}") : string.Empty;
            CrashRows.Add(new CrashRow(
                c.Time.ToString("dd.MM.yyyy HH:mm"),
                bsod ? Loc.T("Cr.Bsod") + " · " + i.Name : Loc.T(c.PowerButton ? "Cr.PowerButton" : "Cr.Unexpected"),
                c.Code == 0 ? string.Empty : c.CodeHex,
                en ? i.WhatEn : i.WhatTr,
                en ? i.CauseEn : i.CauseTr,
                extra,
                bsod ? "High" : "Medium",
                bsod ? "\uE7BA" : "\uE7E8"));
        }

        var blue = crashes.Count(c => c.Kind == CrashKind.BlueScreen);
        var other = crashes.Count - blue;
        CrashSummary = crashes.Count == 0 ? "✓ " + Loc.T("Cr.Clean") : Loc.F("Cr.Summary", blue, other);
        var top = crashes.Where(c => c.Kind == CrashKind.BlueScreen).GroupBy(c => c.Code).OrderByDescending(g => g.Count()).FirstOrDefault();
        CrashAdvice = top is not null
            ? Loc.F("Cr.Top", top.First().Info.Name, top.Count(), en ? top.First().Info.CauseEn : top.First().Info.CauseTr)
            : other >= 3 ? Loc.T("Cr.ManyUnexpected")
            : string.Empty;
        if (crashes.Any(c => MemoryCodes.Contains(c.Code)))
        {
            CrashAdvice += (CrashAdvice.Length > 0 ? " " : string.Empty) + Loc.T("Cr.MemoryHint");
        }
    }

    [RelayCommand]
    private async Task RunHealthCheckAsync()
    {
        if (HealthBusy)
        {
            return;
        }

        HealthBusy = true;
        HealthRows.Clear();
        HealthStatus = AppHost.IsAdmin ? Loc.T("Hc.Running") : Loc.T("Hc.NoAdmin");
        try
        {
            var progress = new Progress<string>(step => HealthStatus = Loc.T("Hc.Step." + step) + "…");
            var items = await new HealthCheck(AppHost.Runner).RunAsync(AppHost.IsAdmin, progress);

            // live GPU temperature and graphics driver age complete the picture
            var gpu = await Task.Run(Performance.GpuSensors.Read);
            var age = Report?.Hardware.Gpus.Select(g => g.DriverAgeDays).DefaultIfEmpty(0).Max() ?? 0;
            foreach (var it in items)
            {
                HealthRows.Add(Row(Loc.T("Hc." + it.Id), it.Detail, it.State));
            }

            HealthRows.Add(Row(Loc.T("Hc.gpu"), gpu.TempC > 0 ? $"{gpu.TempC:0} °C" : Loc.T("Gpu.NA"),
                gpu.TempC <= 0 ? HealthState.Skipped : gpu.TempC >= 85 ? HealthState.Problem : gpu.TempC >= 75 ? HealthState.Warning : HealthState.Ok));
            HealthRows.Add(Row(Loc.T("Hc.driver"), age > 0 ? Loc.F("Hc.DriverAge", age) : string.Empty,
                age <= 0 ? HealthState.Skipped : age > 365 ? HealthState.Warning : HealthState.Ok));
            var problems = items.Count(i => i.State == HealthState.Problem);
            HealthStatus = problems == 0 ? "✓ " + Loc.T("Hc.AllOk") : Loc.F("Hc.Problems", problems);
            Log.Info("Health check: " + string.Join("; ", items.Select(i => $"{i.Id}={i.State} {i.Detail}")));
        }
        finally
        {
            HealthBusy = false;
        }
    }

    private static HealthRow Row(string name, string detail, HealthState s) => s switch
    {
        HealthState.Ok => new HealthRow(name, detail.Length > 0 ? detail : Loc.T("Hc.Ok"), "Ok", "✓"),
        HealthState.Warning => new HealthRow(name, detail, "Medium", "!"),
        HealthState.Problem => new HealthRow(name, (detail.Length > 0 ? detail + " · " : string.Empty) + Loc.T("Hc.Fix"), "Err", "✗"),
        _ => new HealthRow(name, detail.Length > 0 ? detail : Loc.T("Hc.Skipped"), "Info", "–"),
    };

    /// <summary>Windows Memory Diagnostic (asks the user to restart now or at next boot).</summary>
    [RelayCommand]
    private static void RunMemoryDiagnostic()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("mdsched.exe") { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Error("mdsched", ex);
        }
    }
}
