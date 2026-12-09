using System.Diagnostics;
using System.Globalization;

namespace SetupPack.Performance;

public sealed record FrameEvent(string Application, int ProcessId, double FrameTimeMs);

/// <summary>
/// Runs Intel PresentMon (MIT, ETW based: no injection, anti-cheat safe) and streams frame times.
/// The console build is downloaded from the official GitHub release on first use.
/// </summary>
public sealed class PresentMonSession : IAsyncDisposable
{
    public const string Version = "2.6.1";
    public static readonly Uri DownloadUri = new($"https://github.com/GameTechDev/PresentMon/releases/download/v{Version}/PresentMon-{Version}-x64.exe");

    private Process? _process;

    public event Action<FrameEvent>? Frame;

    public static string ExePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SetupPack", "tools", $"PresentMon-{Version}-x64.exe");

    public static async Task<string> EnsureDownloadedAsync(CancellationToken ct = default)
    {
        if (File.Exists(ExePath))
        {
            return ExePath;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(ExePath)!);
        using var http = new HttpClient();
        var tmp = ExePath + ".part";
        await using (var fs = File.Create(tmp))
        {
            await using var s = await http.GetStreamAsync(DownloadUri, ct).ConfigureAwait(false);
            await s.CopyToAsync(fs, ct).ConfigureAwait(false);
        }

        if (!AuthenticodeCheck.IsSignedBy(tmp, "Intel"))
        {
            File.Delete(tmp);
            throw new InvalidOperationException("PresentMon signature check failed");
        }

        File.Move(tmp, ExePath, overwrite: true);
        return ExePath;
    }

    public void Start(string exe)
    {
        var psi = new ProcessStartInfo(exe, "--output_stdout --stop_existing_session --session_name SetupPack --no_console_stats --v1_metrics")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        _process = Process.Start(psi) ?? throw new InvalidOperationException("PresentMon did not start");
        _ = Task.Run(ReadLoopAsync);
    }

    /// <summary>Parses a CSV header and returns the indexes of application, pid and frame time columns.</summary>
    public static (int App, int Pid, int FrameTime) ParseHeader(string header)
    {
        var cols = header.Split(',');
        var app = Array.IndexOf(cols, "Application");
        var pid = Array.IndexOf(cols, "ProcessID");
        var ft = Array.IndexOf(cols, "MsBetweenPresents");
        if (ft < 0)
        {
            ft = Array.IndexOf(cols, "FrameTime");
        }

        return (app, pid, ft);
    }

    public static FrameEvent? ParseLine(string line, (int App, int Pid, int FrameTime) idx)
    {
        var c = line.Split(',');
        if (idx.App < 0 || idx.FrameTime < 0 || c.Length <= Math.Max(idx.FrameTime, idx.Pid))
        {
            return null;
        }

        return double.TryParse(c[idx.FrameTime], NumberStyles.Float, CultureInfo.InvariantCulture, out var ft)
            ? new FrameEvent(c[idx.App], int.TryParse(c[idx.Pid], out var p) ? p : 0, ft)
            : null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_process is { HasExited: false })
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync().ConfigureAwait(false);
        }

        _process?.Dispose();
    }

    private async Task ReadLoopAsync()
    {
        var reader = _process!.StandardOutput;
        var header = await reader.ReadLineAsync().ConfigureAwait(false);
        if (header is null)
        {
            return;
        }

        var idx = ParseHeader(header);
        string? line;
        while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) is not null)
        {
            if (ParseLine(line, idx) is { } e)
            {
                Frame?.Invoke(e);
            }
        }
    }
}

internal static class AuthenticodeCheck
{
    public static bool IsSignedBy(string file, string subjectContains)
    {
        try
        {
#pragma warning disable SYSLIB0057
            using var cert = System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(file);
#pragma warning restore SYSLIB0057
            return cert.Subject.Contains(subjectContains, StringComparison.OrdinalIgnoreCase);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }
}
