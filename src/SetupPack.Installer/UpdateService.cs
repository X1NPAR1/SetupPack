using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SetupPack.Installer;

public sealed record UpdateInfo(Version Version, string Tag, string Notes, string SetupUrl, string SetupName, long SetupSize, string ShaUrl, string PageUrl);

/// <summary>
/// Self-update from GitHub Releases. The release must carry the setup EXE and a matching
/// "<setup>.sha256" file; the download is rejected unless its SHA256 matches.
/// </summary>
public sealed class UpdateService(HttpClient http, string repo = "X1NPAR1/SetupPack")
{
    public static string DownloadDir => Path.Combine(Path.GetTempPath(), "SetupPack-update");

    public async Task<UpdateInfo?> CheckAsync(Version current, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repo}/releases/latest");
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("SetupPack", current.ToString()));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            return null;
        }

        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var info = Parse(json);
        return info is not null && info.Version > current ? info : null;
    }

    public static UpdateInfo? Parse(string json)
    {
        var r = JsonSerializer.Deserialize<Release>(json);
        if (r?.TagName is null || r.Draft || r.Prerelease || !Version.TryParse(r.TagName.TrimStart('v', 'V'), out var v))
        {
            return null;
        }

        var setup = r.Assets?.FirstOrDefault(a => a.Name.StartsWith("SetupPack-Setup", StringComparison.OrdinalIgnoreCase) && a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        var sha = setup is null ? null : r.Assets!.FirstOrDefault(a => a.Name.Equals(setup.Name + ".sha256", StringComparison.OrdinalIgnoreCase));
        return setup is null || sha is null
            ? null
            : new UpdateInfo(v, r.TagName, r.Body ?? string.Empty, setup.Url, setup.Name, setup.Size, sha.Url, r.HtmlUrl ?? string.Empty);
    }

    /// <summary>Downloads the setup, verifies SHA256 and returns its path. Throws if verification fails.</summary>
    public async Task<string> DownloadAsync(UpdateInfo u, IProgress<double>? progress, CancellationToken ct = default)
    {
        Directory.CreateDirectory(DownloadDir);
        var expected = ParseSha(await http.GetStringAsync(u.ShaUrl, ct).ConfigureAwait(false));
        var path = Path.Combine(DownloadDir, u.SetupName);
        using (var resp = await http.GetAsync(u.SetupUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? u.SetupSize;
            await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var dst = File.Create(path);
            var buffer = new byte[81920];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                done += n;
                progress?.Report(total > 0 ? done * 100.0 / total : 0);
            }
        }

        var actual = await Sha256Async(path, ct).ConfigureAwait(false);
        if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(path);
            throw new InvalidOperationException($"SHA256 mismatch: expected {expected}, got {actual}");
        }

        return path;
    }

    /// <summary>Runs the verified setup silently; it closes this app, updates it and starts it again.</summary>
    public static void InstallAndRestart(string setupPath) =>
        Process.Start(new ProcessStartInfo(setupPath, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS") { UseShellExecute = true });

    /// <summary>Accepts "hash", "hash  file" or "hash *file" (sha256sum / Get-FileHash style).</summary>
    public static string ParseSha(string text)
    {
        var token = text.Trim().Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        if (token.Length != 64 || !token.All(Uri.IsHexDigit))
        {
            throw new InvalidOperationException("Invalid .sha256 file");
        }

        return token.ToLowerInvariant();
    }

    public static async Task<string> Sha256Async(string path, CancellationToken ct = default)
    {
        await using var fs = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false)).ToLowerInvariant();
    }

    private sealed record Asset(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("browser_download_url")] string Url,
        [property: JsonPropertyName("size")] long Size);

    private sealed record Release(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("body")] string? Body,
        [property: JsonPropertyName("html_url")] string? HtmlUrl,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("prerelease")] bool Prerelease,
        [property: JsonPropertyName("assets")] List<Asset>? Assets);
}
