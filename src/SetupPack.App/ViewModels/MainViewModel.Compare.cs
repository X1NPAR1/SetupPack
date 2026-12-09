using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SetupPack.Core.Models;
using SetupPack.Performance;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

public sealed record CompareRow(string Metric, string Before, string After, string Change, bool Improved, bool Neutral = false);

/// <summary>Before/after FPS comparison and .sppack export/import.</summary>
public partial class MainViewModel
{
    [ObservableProperty]
    private SessionViewModel? _compareBefore;

    [ObservableProperty]
    private SessionViewModel? _compareAfter;

    [ObservableProperty]
    private string _compareSummary = string.Empty;

    public ObservableCollection<CompareRow> CompareRows { get; } = [];

    partial void OnCompareBeforeChanged(SessionViewModel? value) => RunCompare();

    partial void OnCompareAfterChanged(SessionViewModel? value) => RunCompare();

    private void RunCompare()
    {
        CompareRows.Clear();
        CompareSummary = string.Empty;
        if (CompareBefore is null || CompareAfter is null || CompareBefore == CompareAfter)
        {
            return;
        }

        var en = Localized.Language == "en";
        var deltas = SessionCompare.Compare(CompareBefore.Session, CompareAfter.Session);
        foreach (var d in deltas)
        {
            var name = d.Key switch
            {
                "avg" => en ? "Average FPS" : "Ortalama FPS",
                "low1" => "1% low",
                "low01" => "0.1% low",
                "frametime" => en ? "Median frame time (ms)" : "Medyan kare süresi (ms)",
                _ => en ? "Stutters / min" : "Takılma / dk",
            };
            CompareRows.Add(new CompareRow(name, d.Before.ToString("0.#"), d.After.ToString("0.#"),
                (d.ChangePercent >= 0 ? "+" : string.Empty) + d.ChangePercent.ToString("0.0") + "%", d.Improved, Math.Abs(d.ChangePercent) < 0.5));
        }

        CompareSummary = SessionCompare.Summary(deltas, Localized.Language);
    }

    [RelayCommand]
    private void ExportPack()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "SetupPack (*.sppack)|*.sppack", FileName = $"SetupPack-{Environment.MachineName}.sppack" };
        if (dlg.ShowDialog() != true)
        {
            return;
        }

        new PackProfile
        {
            Profile = Profile,
            Expert = Expert,
            InstallRoot = InstallRoot,
            Apps = Apps.Where(a => a.IsSelected || (a.IsInstalled && !a.Item.IsRuntime)).Select(a => a.Item.Id).ToList(),
            Tweaks = Tweaks.Where(t => t.IsSelected).Select(t => t.Def.Id).ToList(),
            AppProfiles = AppProfiles.Select(p => JsonSerializer.SerializeToElement(p.ToProfile())).ToList(),
        }.Save(dlg.FileName);
        BackupMessage = "✓ " + dlg.FileName;
        Log.Info("Exported " + dlg.FileName);
    }

    [RelayCommand]
    private void ImportPack()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "SetupPack (*.sppack)|*.sppack" };
        if (dlg.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var p = PackProfile.Load(dlg.FileName);
            ApplyPack(p);
            BackupMessage = Localized.Language == "en"
                ? $"✓ Imported: {p.Apps.Count} apps, {p.Tweaks.Count} tweaks selected. Review and press One-Click Setup."
                : $"✓ İçe aktarıldı: {p.Apps.Count} uygulama, {p.Tweaks.Count} ayar seçildi. Kontrol edip Tek Tıkla Hazırla'ya basın.";
            Log.Info("Imported " + dlg.FileName);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException)
        {
            BackupMessage = "✗ " + ex.Message;
        }
    }

    /// <summary>Selects what the pack lists. Nothing is installed or changed until the user starts a run.</summary>
    public void ApplyPack(PackProfile p)
    {
        if (ProfileOptions.Contains(p.Profile))
        {
            Profile = p.Profile;
        }

        Expert = p.Expert;
        if (!string.IsNullOrWhiteSpace(p.InstallRoot))
        {
            InstallRoot = p.InstallRoot;
        }

        foreach (var a in Apps)
        {
            a.IsSelected = !a.IsInstalled && p.Apps.Contains(a.Item.Id);
        }

        foreach (var t in Tweaks)
        {
            t.IsSelected = t.IsCompatible && p.Tweaks.Contains(t.Def.Id);
        }

        foreach (var raw in p.AppProfiles)
        {
            var prof = raw.Deserialize<AppProfile>();
            if (prof is not null && !AppProfiles.Any(x => x.ExePath.Equals(prof.ExePath, StringComparison.OrdinalIgnoreCase)))
            {
                AppProfiles.Add(new AppProfileViewModel(prof));
            }
        }

        SaveProfiles();
        SelectionChanged();
        OnPropertyChanged(nameof(SelectedTweakCount));
    }
}
