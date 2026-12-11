using System.Security.Cryptography;

namespace SetupPack.Backup;

public sealed record BackupSource(string Id, string Path);

public sealed record UserBackupProgress(long DoneBytes, long TotalBytes, int Files, string Current);

public sealed record UserBackupReport(int Copied, int Unchanged, int Failed, long CopiedBytes, IReadOnlyList<string> Errors, string Destination);

/// <summary>
/// Copies the user's personal folders (Desktop, Documents, Pictures, Videos, Music, game saves) to another folder or drive.
/// Incremental: a file whose size and last-write time already match the copy is skipped, so the second run only moves
/// what changed. Each copied file is verified with SHA-256 before it counts as done. Nothing in the source is modified.
/// </summary>
public static class UserDataBackup
{
    private const string Root = "SetupPack Backup";

    public static List<BackupSource> DefaultSources()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string Docs() => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return new List<BackupSource>
        {
            new("desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            new("documents", Docs()),
            new("pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            new("videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
            new("music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
            new("savedgames", Path.Combine(home, "Saved Games")),
        }.Where(s => s.Path.Length > 0 && Directory.Exists(s.Path)).ToList();
    }

    /// <summary>Files under the sources, skipping links/junctions (e.g. "My Music" inside Documents) and unreadable folders.</summary>
    public static IEnumerable<(BackupSource Source, FileInfo File)> Enumerate(IEnumerable<BackupSource> sources)
    {
        var opts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Offline,
        };
        foreach (var s in sources)
        {
            foreach (var f in new DirectoryInfo(s.Path).EnumerateFiles("*", opts))
            {
                yield return (s, f);
            }
        }
    }

    public static (int Files, long Bytes) Measure(IEnumerable<BackupSource> sources)
    {
        int n = 0;
        long b = 0;
        foreach (var (_, f) in Enumerate(sources))
        {
            n++;
            b += f.Length;
        }

        return (n, b);
    }

    public static async Task<UserBackupReport> RunAsync(IReadOnlyList<BackupSource> sources, string destination, IProgress<UserBackupProgress>? progress = null, CancellationToken ct = default)
    {
        var target = Path.Combine(destination, Root, Environment.MachineName);
        Directory.CreateDirectory(target);
        var all = Enumerate(sources).ToList();
        var total = all.Sum(x => x.File.Length);
        long done = 0, copiedBytes = 0;
        int copied = 0, same = 0, failed = 0;
        var errors = new List<string>();
        foreach (var (src, file) in all)
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(src.Path, file.FullName);
            var dest = Path.Combine(target, src.Id, rel);
            progress?.Report(new UserBackupProgress(done, total, copied + same + failed, rel));
            try
            {
                var existing = new FileInfo(dest);
                if (existing.Exists && existing.Length == file.Length && existing.LastWriteTimeUtc == file.LastWriteTimeUtc)
                {
                    same++;
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    var tmp = dest + ".sptmp";
                    await CopyAsync(file.FullName, tmp, ct).ConfigureAwait(false);
                    if (!await SameHashAsync(file.FullName, tmp, ct).ConfigureAwait(false))
                    {
                        File.Delete(tmp);
                        throw new IOException("SHA-256 mismatch after copy");
                    }

                    File.Move(tmp, dest, overwrite: true);
                    File.SetLastWriteTimeUtc(dest, file.LastWriteTimeUtc);
                    copied++;
                    copiedBytes += file.Length;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed++;
                if (errors.Count < 50)
                {
                    errors.Add($"{rel}: {ex.Message}");
                }
            }

            done += file.Length;
        }

        progress?.Report(new UserBackupProgress(total, total, all.Count, string.Empty));
        return new UserBackupReport(copied, same, failed, copiedBytes, errors, target);
    }

    private static async Task CopyAsync(string from, string to, CancellationToken ct)
    {
        await using var i = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, useAsync: true);
        await using var o = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        await i.CopyToAsync(o, ct).ConfigureAwait(false);
    }

    private static async Task<bool> SameHashAsync(string a, string b, CancellationToken ct)
    {
        async Task<byte[]> Hash(string p)
        {
            await using var s = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, useAsync: true);
            return await SHA256.HashDataAsync(s, ct).ConfigureAwait(false);
        }

        var ha = await Hash(a).ConfigureAwait(false);
        var hb = await Hash(b).ConfigureAwait(false);
        return CryptographicOperations.FixedTimeEquals(ha, hb);
    }
}
