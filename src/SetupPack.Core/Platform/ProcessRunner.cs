using System.Diagnostics;
using System.Text;
using SetupPack.Core.Abstractions;

namespace SetupPack.Core.Platform;

public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(
        string fileName,
        string arguments,
        Action<string>? onOutput = null,
        CancellationToken cancellationToken = default)
    {
        using var process = new Process { StartInfo = CreateStartInfo(fileName, arguments) };
        process.Start();

        // winget and other CLIs redraw progress with '\r', so split on both '\r' and '\n'.
        var stdoutTask = ReadSegmentsAsync(process.StandardOutput, onOutput);
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // already exited
            }

            throw;
        }

        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);
        return new ProcessResult(process.ExitCode, stdout, stderr);
    }

    public static ProcessResult RunSync(string fileName, string arguments)
    {
        using var process = Process.Start(CreateStartInfo(fileName, arguments))!;
        var outTask = process.StandardOutput.ReadToEndAsync();
        var errTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return new ProcessResult(process.ExitCode, outTask.Result, errTask.Result);
    }

    private static async Task<string> ReadSegmentsAsync(StreamReader reader, Action<string>? onSegment)
    {
        var all = new StringBuilder();
        var segment = new StringBuilder();
        var buffer = new char[1024];
        int read;
        while ((read = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
        {
            all.Append(buffer, 0, read);
            for (var i = 0; i < read; i++)
            {
                var c = buffer[i];
                if (c is '\r' or '\n')
                {
                    if (segment.Length > 0)
                    {
                        onSegment?.Invoke(segment.ToString());
                        segment.Clear();
                    }
                }
                else
                {
                    segment.Append(c);
                }
            }
        }

        if (segment.Length > 0)
        {
            onSegment?.Invoke(segment.ToString());
        }

        return all.ToString();
    }

    private static ProcessStartInfo CreateStartInfo(string fileName, string arguments) => new(fileName, arguments)
    {
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true,
        StandardOutputEncoding = Encoding.UTF8,
        StandardErrorEncoding = Encoding.UTF8,
    };
}
