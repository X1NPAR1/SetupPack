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
    Cancelled,
}

public enum JobKind
{
    Install,
    Upgrade,
    Uninstall,
}

public sealed class InstallJob(AppItem item, JobKind kind = JobKind.Install)
{
    public AppItem Item { get; } = item;

    public JobKind Kind { get; } = kind;

    public InstallStatus Status { get; set; } = InstallStatus.Pending;

    public double ItemPercent { get; set; }

    public string Detail { get; set; } = string.Empty;

    public bool NeedsReboot { get; set; }

    public int Attempts { get; set; }
}

public interface IPackageInstaller
{
    Task<WingetResult> InstallAsync(string wingetId, string? extraArgs, Action<double, double>? progress, CancellationToken ct);

    Task<WingetResult> UpgradeAsync(string wingetId, Action<double, double>? progress, CancellationToken ct) => InstallAsync(wingetId, null, progress, ct);

    Task<WingetResult> UninstallAsync(string wingetId, CancellationToken ct) => Task.FromResult(new WingetResult(WingetOutcome.Installed, 0, string.Empty));
}

public sealed class WingetPackageInstaller(WingetClient client) : IPackageInstaller
{
    public Task<WingetResult> InstallAsync(string wingetId, string? extraArgs, Action<double, double>? progress, CancellationToken ct)
        => client.InstallAsync(wingetId, extraArgs, progress, ct);

    public Task<WingetResult> UpgradeAsync(string wingetId, Action<double, double>? progress, CancellationToken ct)
        => client.UpgradeAsync(wingetId, progress, ct);

    public Task<WingetResult> UninstallAsync(string wingetId, CancellationToken ct) => client.UninstallAsync(wingetId, ct);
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

    /// <summary>Per-app install folders chosen before starting (item id → exact folder); they win over <see cref="InstallRoot"/>.</summary>
    public IReadOnlyDictionary<string, string>? Locations { get; init; }

    /// <summary>The folder an app goes to under a root: root\App Name.</summary>
    public static string DefaultFolder(AppItem item, string installRoot) =>
        Path.Combine(installRoot, string.Concat(item.Name.Split(Path.GetInvalidFileNameChars())).Trim());

    public static string? ArgsFor(AppItem item, string? installRoot, string? exactLocation = null)
    {
        if (!SupportsCustomLocation(item))
        {
            return item.ExtraArgs;
        }

        var location = !string.IsNullOrWhiteSpace(exactLocation) ? exactLocation
            : !string.IsNullOrWhiteSpace(installRoot) ? DefaultFolder(item, installRoot)
            : null;
        return location is null ? item.ExtraArgs : $"{item.ExtraArgs} --location \"{location}\"".Trim();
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

    /// <summary>Queues upgrades or uninstalls (no dependency ordering; never skipped as "already installed").</summary>
    public void PlanOperations(IEnumerable<AppItem> items, JobKind kind)
    {
        Jobs.Clear();
        foreach (var item in items)
        {
            Jobs.Add(new InstallJob(item, kind));
            Tracker.Add(item.Id, kind == JobKind.Uninstall ? 5 : item.SizeMb);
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

    // ---------- queue control ----------
    private enum Interrupt
    {
        None,
        Pause,
        Cancel,
        Preempt,
    }

    private readonly object _gate = new();
    private TaskCompletionSource _resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private CancellationTokenSource? _currentCts;
    private InstallJob? _current;
    private Interrupt _interrupt;

    public bool IsPaused { get; private set; }

    public InstallJob? Current => _current;

    public event Action? QueueChanged;

    /// <summary>Pauses the queue. The running download is stopped and put back at the front.</summary>
    public void Pause()
    {
        lock (_gate)
        {
            if (IsPaused)
            {
                return;
            }

            IsPaused = true;
            _resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            StopCurrent(Interrupt.Pause);
        }

        QueueChanged?.Invoke();
    }

    public void Resume()
    {
        lock (_gate)
        {
            IsPaused = false;
            _resume.TrySetResult();
        }

        QueueChanged?.Invoke();
    }

    /// <summary>Cancels one job: removes it from the queue or stops it if it is running.</summary>
    public void Cancel(InstallJob job)
    {
        lock (_gate)
        {
            if (job == _current)
            {
                StopCurrent(Interrupt.Cancel);
                return;
            }

            if (job.Status == InstallStatus.Pending)
            {
                Update(job, InstallStatus.Cancelled, 1, "İptal edildi / Cancelled");
            }
        }

        QueueChanged?.Invoke();
    }

    /// <summary>Moves a waiting job so it runs right after the current one.</summary>
    public void MoveToFront(InstallJob job)
    {
        lock (_gate)
        {
            if (job.Status != InstallStatus.Pending || !Jobs.Remove(job))
            {
                return;
            }

            var at = _current is null ? 0 : Jobs.IndexOf(_current) + 1;
            Jobs.Insert(Math.Clamp(at, 0, Jobs.Count), job);
        }

        QueueChanged?.Invoke();
    }

    /// <summary>Starts a waiting job now: the current download is paused and resumes right after it.</summary>
    public void StartNow(InstallJob job)
    {
        lock (_gate)
        {
            if (job.Status != InstallStatus.Pending || !Jobs.Remove(job))
            {
                return;
            }

            var at = _current is null ? 0 : Jobs.IndexOf(_current);
            Jobs.Insert(Math.Max(0, at), job);
            StopCurrent(Interrupt.Preempt);
        }

        QueueChanged?.Invoke();
    }

    private void StopCurrent(Interrupt reason)
    {
        if (_current is not null && _currentCts is not null)
        {
            _interrupt = reason;
            _currentCts.Cancel();
        }
    }

    private InstallJob? NextPending()
    {
        lock (_gate)
        {
            return Jobs.FirstOrDefault(j => j.Status == InstallStatus.Pending);
        }
    }

    public async Task RunAsync(CancellationToken ct)
    {
        var installed = installedNames();
        while (NextPending() is { } job)
        {
            ct.ThrowIfCancellationRequested();
            Task wait;
            lock (_gate)
            {
                wait = IsPaused ? _resume.Task : Task.CompletedTask;
            }

            await wait.WaitAsync(ct).ConfigureAwait(false);
            job = NextPending();
            if (job is null)
            {
                break;
            }

            if (job.Kind == JobKind.Install && IsInstalled(job.Item, installed))
            {
                Update(job, InstallStatus.Skipped, 1, "Zaten kurulu / Already installed");
                continue;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            lock (_gate)
            {
                _current = job;
                _currentCts = cts;
                _interrupt = Interrupt.None;
            }

            try
            {
                await RunJobAsync(job, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                switch (_interrupt)
                {
                    case Interrupt.Cancel:
                        Update(job, InstallStatus.Cancelled, 1, "İptal edildi / Cancelled");
                        break;
                    default:
                        // paused or pre-empted: back to waiting, it restarts later
                        Update(job, InstallStatus.Pending, 0, _interrupt == Interrupt.Pause ? "Duraklatıldı / Paused" : "Beklemede / Waiting");
                        break;
                }
            }
            finally
            {
                lock (_gate)
                {
                    _current = null;
                    _currentCts = null;
                }
            }
        }
    }

    private async Task RunJobAsync(InstallJob job, CancellationToken ct)
    {
        for (job.Attempts = 1; job.Attempts <= MaxAttempts; job.Attempts++)
        {
            Update(job, InstallStatus.Downloading, 0, string.Empty);
            Action<double, double> onProgress = (done, total) =>
            {
                var frac = total <= 0 ? 0 : done / total;
                if (frac >= 1 && job.Status == InstallStatus.Downloading)
                {
                    job.Status = InstallStatus.Installing;
                }

                var overall = job.Status == InstallStatus.Installing ? DownloadShare + ((1 - DownloadShare) * 0.5) : frac * DownloadShare;
                Update(job, job.Status, overall, total == 100 ? $"%{done:0}" : $"{done:0.0} / {total:0.0} MB");
            };
            if (job.Kind == JobKind.Uninstall)
            {
                Update(job, InstallStatus.Installing, 0.5, "Kaldırılıyor / Uninstalling");
            }

            var result = job.Kind switch
            {
                JobKind.Upgrade => await installer.UpgradeAsync(job.Item.WingetId, onProgress, ct).ConfigureAwait(false),
                JobKind.Uninstall => await installer.UninstallAsync(job.Item.WingetId, ct).ConfigureAwait(false),
                _ => await installer.InstallAsync(job.Item.WingetId, ArgsFor(job.Item, InstallRoot, Locations?.GetValueOrDefault(job.Item.Id)), onProgress, ct).ConfigureAwait(false),
            };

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
