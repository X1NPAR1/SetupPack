using System.Globalization;
using System.Text.RegularExpressions;
using SetupPack.Core.Abstractions;

namespace SetupPack.Installer;

public enum WingetOutcome
{
    Installed,
    AlreadyInstalled,
    RebootRequired,
    Failed,
}

public sealed record WingetResult(WingetOutcome Outcome, int ExitCode, string Log);

public sealed record UpgradeItem(string Name, string Id, string Version, string Available);

/// <summary>
/// Thin wrapper over the winget CLI. winget downloads from the manifest's official URL and checks the
/// installer SHA256 from the manifest before running it, so every install is hash-verified.
/// </summary>
public sealed partial class WingetClient(IProcessRunner runner)
{
    private const string Common = "--accept-source-agreements --disable-interactivity";

    public const int AlreadyInstalledCode = unchecked((int)0x8A15002B);
    public const int PackageAlreadyInstalled = unchecked((int)0x8A150061);
    public const int RebootToFinish = unchecked((int)0x8A150109);
    public const int RebootInitiated = unchecked((int)0x8A15010A);

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            return (await runner.RunAsync("winget", "--version", null, ct).ConfigureAwait(false)).Success;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    public async Task<bool> IsInstalledAsync(string wingetId, CancellationToken ct = default)
    {
        var r = await runner.RunAsync("winget", $"list --id {wingetId} -e {Common}", null, ct).ConfigureAwait(false);
        return r.Success && r.StdOut.Contains(wingetId, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Installs or upgrades a package. Progress reports (downloadedMb, totalMb) or (percent, 100).</summary>
    public async Task<WingetResult> InstallAsync(string wingetId, string? extraArgs, Action<double, double>? progress, CancellationToken ct = default)
    {
        // With redirected output winget prints no progress bar, so real bytes are measured by watching
        // its download folder grow against the installer's Content-Length.
        var totalMb = await GetInstallerSizeMbAsync(wingetId, ct).ConfigureAwait(false);
        var started = DateTime.Now;
        var parsed = false;
        using var pollCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var poll = Task.Run(
            async () =>
            {
                while (!pollCts.IsCancellationRequested)
                {
                    if (!parsed && totalMb > 0)
                    {
                        progress?.Invoke(Math.Min(DownloadedMbSince(started), totalMb), totalMb);
                    }

                    await Task.Delay(250, pollCts.Token).ConfigureAwait(false);
                }
            },
            pollCts.Token);

        var args = $"install --id {wingetId} -e --silent --accept-package-agreements {Common} {extraArgs}".Trim();
        var r = await runner.RunAsync("winget", args, line => parsed |= ParseProgress(line, progress), ct).ConfigureAwait(false);
        await pollCts.CancelAsync().ConfigureAwait(false);
        try
        {
            await poll.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        return new WingetResult(Classify(r.ExitCode), r.ExitCode, r.StdOut + r.StdErr);
    }

    /// <summary>Reads "Installer Url" from winget show and returns its Content-Length in MB (0 when unknown).</summary>
    public async Task<double> GetInstallerSizeMbAsync(string wingetId, CancellationToken ct = default)
    {
        try
        {
            var show = await runner.RunAsync("winget", $"show --id {wingetId} -e {Common}", null, ct).ConfigureAwait(false);
            var m = InstallerUrlRegex().Match(show.StdOut);
            if (!m.Success)
            {
                return 0;
            }

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var req = new HttpRequestMessage(HttpMethod.Head, m.Groups[1].Value.Trim());
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            return (resp.Content.Headers.ContentLength ?? 0) / 1048576.0;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UriFormatException or InvalidOperationException)
        {
            return 0;
        }
    }

    public static string DownloadFolder => Path.Combine(Path.GetTempPath(), "WinGet");

    private static double DownloadedMbSince(DateTime started)
    {
        try
        {
            var dir = new DirectoryInfo(DownloadFolder);
            return !dir.Exists ? 0 : dir.EnumerateFiles("*", SearchOption.AllDirectories)
                .Where(f => f.LastWriteTime >= started.AddSeconds(-2))
                .Sum(f => f.Length) / 1048576.0;
        }
        catch (IOException)
        {
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>Installed packages with a newer version available ("winget upgrade").</summary>
    public async Task<List<UpgradeItem>> ListUpgradesAsync(CancellationToken ct = default)
    {
        var r = await runner.RunAsync("winget", $"upgrade --include-unknown {Common}", null, ct).ConfigureAwait(false);
        return ParseUpgrades(r.StdOut);
    }

    public async Task<WingetResult> UpgradeAsync(string wingetId, Action<double, double>? progress, CancellationToken ct = default)
    {
        var r = await runner.RunAsync("winget", $"upgrade --id {wingetId} -e --silent --accept-package-agreements {Common}", line => ParseProgress(line, progress), ct).ConfigureAwait(false);
        return new WingetResult(Classify(r.ExitCode), r.ExitCode, r.StdOut + r.StdErr);
    }

    /// <summary>
    /// Parses winget's table output in any UI language: the header line above the "-----" line gives the
    /// column start positions; rows are cut at those positions. Footer lines ("N upgrades available") are skipped.
    /// </summary>
    public static List<UpgradeItem> ParseUpgrades(string output)
    {
        var lines = output.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\r", "\n", StringComparison.Ordinal).Split('\n')
            .Select(l => l.TrimEnd())
            .Select(l => l.Contains('█', StringComparison.Ordinal) || l.Contains('▒', StringComparison.Ordinal) ? string.Empty : l)
            .Where(l => l.Length > 0)
            .ToList();
        var dash = lines.FindIndex(l => l.Length > 20 && l.All(c => c == '-'));
        if (dash < 1)
        {
            return [];
        }

        var header = lines[dash - 1];
        var starts = new List<int>();
        for (var i = 0; i < header.Length; i++)
        {
            if (header[i] != ' ' && (i == 0 || header[i - 1] == ' '))
            {
                starts.Add(i);
            }
        }

        if (starts.Count < 4)
        {
            return [];
        }

        var result = new List<UpgradeItem>();
        foreach (var line in lines.Skip(dash + 1))
        {
            if (line.Length < starts[3] + 1)
            {
                continue; // footer / notes
            }

            string Col(int c) => line.Length <= starts[c] ? string.Empty
                : (c + 1 < starts.Count ? line[starts[c]..Math.Min(line.Length, starts[c + 1])] : line[starts[c]..]).Trim();
            var id = Col(1);
            if (id.Length == 0 || id.Contains(' ', StringComparison.Ordinal))
            {
                continue;
            }

            result.Add(new UpgradeItem(Col(0).TrimEnd('…'), id, Col(2), Col(3)));
        }

        return result;
    }

    public async Task<WingetResult> UninstallAsync(string wingetId, CancellationToken ct = default)
    {
        var r = await runner.RunAsync("winget", $"uninstall --id {wingetId} -e --silent {Common}", null, ct).ConfigureAwait(false);
        return new WingetResult(r.Success ? WingetOutcome.Installed : WingetOutcome.Failed, r.ExitCode, r.StdOut + r.StdErr);
    }

    public static WingetOutcome Classify(int exitCode) => exitCode switch
    {
        0 => WingetOutcome.Installed,
        AlreadyInstalledCode or PackageAlreadyInstalled => WingetOutcome.AlreadyInstalled,
        RebootToFinish or RebootInitiated or 3010 or 1641 => WingetOutcome.RebootRequired,
        _ => WingetOutcome.Failed,
    };

    /// <summary>Parses winget progress lines like "██▒▒  12.5 MB / 45.0 MB" or "███  42%".</summary>
    public static bool ParseProgress(string line, Action<double, double>? progress)
    {
        var m = SizeRegex().Match(line);
        if (m.Success)
        {
            var done = ToMb(m.Groups[1].Value, m.Groups[2].Value);
            var total = ToMb(m.Groups[3].Value, m.Groups[4].Value);
            if (total > 0)
            {
                progress?.Invoke(done, total);
                return true;
            }
        }

        var p = PercentRegex().Match(line);
        if (p.Success)
        {
            progress?.Invoke(double.Parse(p.Groups[1].Value, CultureInfo.InvariantCulture), 100);
            return true;
        }

        return false;
    }

    private static double ToMb(string value, string unit)
    {
        var v = double.Parse(value.Replace(',', '.'), CultureInfo.InvariantCulture);
        return unit.ToUpperInvariant() switch
        {
            "KB" => v / 1024,
            "GB" => v * 1024,
            "B" => v / (1024 * 1024),
            _ => v,
        };
    }

    [GeneratedRegex(@"([\d.,]+)\s*(B|KB|MB|GB)\s*/\s*([\d.,]+)\s*(B|KB|MB|GB)", RegexOptions.IgnoreCase)]
    private static partial Regex SizeRegex();

    [GeneratedRegex(@"(?:Installer Url|Yükleyici URL'si|Installer-URL)\s*:\s*(\S+)", RegexOptions.IgnoreCase)]
    private static partial Regex InstallerUrlRegex();

    [GeneratedRegex(@"(\d{1,3})\s*%")]
    private static partial Regex PercentRegex();
}
