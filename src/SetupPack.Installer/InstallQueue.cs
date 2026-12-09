using System.Text.RegularExpressions;
using SetupPack.Core.Models;

namespace SetupPack.Installer;

public enum InstallStatus
{
    Pending,
    Downloading,
    Installing,
    Completed,
    Skipped,
    Failed,
}

public sealed class InstallJob(AppItem item)
{
    public AppItem Item { get; } = item;

    public InstallStatus Status { get; set; } = InstallStatus.Pending;

    public double ItemPercent { get; set; }

    public string Detail { get; set; } = string.Empty;

    public bool NeedsReboot { get; set; }

    public int Attempts { get; set; }
}

public interface IPackageInstaller
{
    Task<WingetResult> InstallAsync(string wingetId, string? extraArgs, Action<double, double>? progress, CancellationToken ct);
}

public sealed class WingetPackageInstaller(WingetClient client) : IPackageInstaller
{
    public Task<WingetResult> InstallAsync(string wingetId, string? extraArgs, Action<double, double>? progress, CancellationToken ct)
        => client.InstallAsync(wingetId, extraArgs, progress, ct);
}

/// <summary>
/// Installs items one at a time (MSI holds a global lock), in dependency order, with retry and
/// exponential back-off. Already installed items are skipped. Download is 80 % and install 20 % of
/// an item's weight for the overall bar.
/// </summary>
public sealed class InstallQueue(IPackageInstaller installer, Func<IReadOnlyList<string>> installedNames)
{
    public const double DownloadShare = 0.8;

    public int MaxAttempts { get; init; } = 3;

    public TimeSpan BaseDelay { get; init; } = TimeSpan.FromSeconds(2);

    public ProgressTracker Tracker { get; init; } = new();

    /// <summary>Custom install root, e.g. "D:\Programs". Null = installer default (Program Files).</summary>
    public string? InstallRoot { get; init; }

    /// <summary>Runtimes and Microsoft Store packages always install to the system location.</summary>
    public static bool SupportsCustomLocation(AppItem item) =>
        !item.IsRuntime
        && !(item.WingetId.Length == 12 && item.WingetId.All(char.IsLetterOrDigit))
        && item.ExtraArgs?.Contains("--location", StringComparison.OrdinalIgnoreCase) != true;

    public static string? ArgsFor(AppItem item, string? installRoot)
    {
        if (string.IsNullOrWhiteSpace(installRoot) || !SupportsCustomLocation(item))
        {
            return item.ExtraArgs;
        }

        var folder = string.Concat(item.Name.Split(Path.GetInvalidFileNameChars())).Trim();
        var location = Path.Combine(installRoot, folder);
        return $"{item.ExtraArgs} --location \"{location}\"".Trim();
    }

    public List<InstallJob> Jobs { get; } = [];

    public event Action<InstallJob>? JobChanged;

    public void Plan(IEnumerable<AppItem> selected, AppCatalog catalog)
    {
        Jobs.Clear();
        foreach (var item in DependencySorter.Sort(selected, catalog))
        {
            Jobs.Add(new InstallJob(item));
            Tracker.Add(item.Id, item.SizeMb);
        }
    }

    public static bool IsInstalled(AppItem item, IReadOnlyList<string> installed) =>
        (item.Detect is { Length: > 0 } pattern
            && installed.Any(n => Regex.IsMatch(n, pattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1))))
        || (item.DetectFile is { Length: > 0 } file && PathExists(file));

    public static bool PathExists(string pattern)
    {
        var path = Environment.ExpandEnvironmentVariables(pattern);
        if (!path.Contains('*', StringComparison.Ordinal))
        {
            return File.Exists(path) || Directory.Exists(path);
        }

        var dir = Path.GetDirectoryName(path)!;
        return Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir, Path.GetFileName(path)).Any();
    }

    public async Task RunAsync(CancellationToken ct)
    {
        var installed = installedNames();
        foreach (var job in Jobs)
        {
            ct.ThrowIfCancellationRequested();
            if (IsInstalled(job.Item, installed))
            {
                Update(job, InstallStatus.Skipped, 1, "Zaten kurulu / Already installed");
                continue;
            }

            await RunJobAsync(job, ct).ConfigureAwait(false);
        }
    }

    private async Task RunJobAsync(InstallJob job, CancellationToken ct)
    {
        for (job.Attempts = 1; job.Attempts <= MaxAttempts; job.Attempts++)
        {
            Update(job, InstallStatus.Downloading, 0, string.Empty);
            var result = await installer.InstallAsync(job.Item.WingetId, ArgsFor(job.Item, InstallRoot), (done, total) =>
            {
                var frac = total <= 0 ? 0 : done / total;
                if (frac >= 1 && job.Status == InstallStatus.Downloading)
                {
                    job.Status = InstallStatus.Installing;
                }

                var overall = job.Status == InstallStatus.Installing ? DownloadShare + ((1 - DownloadShare) * 0.5) : frac * DownloadShare;
                Update(job, job.Status, overall, total == 100 ? $"%{done:0}" : $"{done:0.0} / {total:0.0} MB");
            }, ct).ConfigureAwait(false);

            switch (result.Outcome)
            {
                case WingetOutcome.Installed:
                    Update(job, InstallStatus.Completed, 1, "OK");
                    return;
                case WingetOutcome.AlreadyInstalled:
                    Update(job, InstallStatus.Skipped, 1, "Zaten kurulu ve güncel / Already up to date");
                    return;
                case WingetOutcome.RebootRequired:
                    job.NeedsReboot = true;
                    Update(job, InstallStatus.Completed, 1, "Yeniden başlatma gerekli / Reboot required");
                    return;
                default:
                    if (job.Attempts < MaxAttempts)
                    {
                        Update(job, InstallStatus.Downloading, 0, $"Tekrar deneniyor ({job.Attempts}/{MaxAttempts}) / Retrying");
                        await Task.Delay(BaseDelay * Math.Pow(2, job.Attempts - 1), ct).ConfigureAwait(false);
                    }
                    else
                    {
                        Update(job, InstallStatus.Failed, 1, $"0x{result.ExitCode:X8}: {LastLine(result.Log)}");
                    }

                    break;
            }
        }
    }

    private static string LastLine(string log) =>
        log.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? string.Empty;

    private void Update(InstallJob job, InstallStatus status, double fraction, string detail)
    {
        job.Status = status;
        job.ItemPercent = fraction * 100;
        job.Detail = detail;
        Tracker.Report(job.Item.Id, fraction, job.Item.Name);
        JobChanged?.Invoke(job);
    }
}
