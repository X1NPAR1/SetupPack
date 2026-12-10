using System.Diagnostics;
using System.Runtime.InteropServices;
using SetupPack.Core.Models;

namespace SetupPack.Tweaks;

/// <summary>A cleanable location. Paths may contain environment variables and "*" in the last segment(s).</summary>
public sealed record CleanTarget(
    string Id,
    Localized Name,
    Localized Description,
    IReadOnlyList<string> Paths,
    bool NeedsAdmin = false,
    string? BlockedByProcess = null,
    bool Recommended = true);

public sealed record CleanScan(CleanTarget Target, long Bytes, int Files);

public sealed record CleanResult(CleanTarget Target, long FreedBytes, int Deleted, int Skipped, string? Note);

/// <summary>
/// Measures and removes temporary data. Only files are deleted (folders are kept), files in use are
/// skipped, and a browser cache is never touched while that browser is running.
/// </summary>
public static class Cleaner
{
    public static IReadOnlyList<CleanTarget> Targets { get; } =
    [
        new("temp.user", new("Kullanıcı geçici dosyaları", "User temp files"), new("%TEMP% klasörü", "%TEMP% folder"), [@"%TEMP%"]),
        new("temp.windows", new("Windows geçici dosyaları", "Windows temp files"), new(@"C:\Windows\Temp", @"C:\Windows\Temp"), [@"%windir%\Temp"], NeedsAdmin: true),
        new("wu.cache", new("Windows Update indirme önbelleği", "Windows Update download cache"), new("Kurulmuş güncellemelerin indirme dosyaları", "Downloads of already installed updates"), [@"%windir%\SoftwareDistribution\Download"], NeedsAdmin: true),
        new("do.cache", new("Teslim İyileştirme önbelleği", "Delivery Optimization cache"), new("Güncelleme paylaşım önbelleği", "Update sharing cache"), [@"%windir%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"], NeedsAdmin: true),
        new("thumbs", new("Küçük resim önbelleği", "Thumbnail cache"), new("Gerektiğinde yeniden oluşturulur", "Rebuilt when needed"), [@"%LOCALAPPDATA%\Microsoft\Windows\Explorer\thumbcache_*.db", @"%LOCALAPPDATA%\Microsoft\Windows\Explorer\iconcache_*.db"], BlockedByProcess: null),
        new("shader.dx", new("DirectX gölgelendirici önbelleği", "DirectX shader cache"), new("Oyunlar ilk açılışta yeniden derler", "Games rebuild it on first launch"), [@"%LOCALAPPDATA%\D3DSCache"]),
        new("shader.gpu", new("NVIDIA / AMD gölgelendirici önbelleği", "NVIDIA / AMD shader cache"), new("Sürücü güncellemesinden sonra takılma yapıyorsa temizleyin", "Clear if games stutter after a driver update"), [@"%LOCALAPPDATA%\NVIDIA\DXCache", @"%LOCALAPPDATA%\NVIDIA\GLCache", @"%LOCALAPPDATA%\AMD\DxCache", @"%LOCALAPPDATA%\AMD\DxcCache", @"%LOCALAPPDATA%\AMD\VkCache"], Recommended: false),
        new("browser.chrome", new("Chrome önbelleği", "Chrome cache"), new("Şifreler ve geçmiş silinmez", "Passwords and history are kept"), [@"%LOCALAPPDATA%\Google\Chrome\User Data\*\Cache\Cache_Data", @"%LOCALAPPDATA%\Google\Chrome\User Data\*\Code Cache"], BlockedByProcess: "chrome"),
        new("browser.edge", new("Edge önbelleği", "Edge cache"), new("Şifreler ve geçmiş silinmez", "Passwords and history are kept"), [@"%LOCALAPPDATA%\Microsoft\Edge\User Data\*\Cache\Cache_Data", @"%LOCALAPPDATA%\Microsoft\Edge\User Data\*\Code Cache"], BlockedByProcess: "msedge"),
        new("browser.brave", new("Brave önbelleği", "Brave cache"), new("Şifreler ve geçmiş silinmez", "Passwords and history are kept"), [@"%LOCALAPPDATA%\BraveSoftware\Brave-Browser\User Data\*\Cache\Cache_Data", @"%LOCALAPPDATA%\BraveSoftware\Brave-Browser\User Data\*\Code Cache"], BlockedByProcess: "brave"),
        new("browser.firefox", new("Firefox önbelleği", "Firefox cache"), new("Şifreler ve geçmiş silinmez", "Passwords and history are kept"), [@"%LOCALAPPDATA%\Mozilla\Firefox\Profiles\*\cache2"], BlockedByProcess: "firefox"),
        new("dumps", new("Çökme dökümleri ve hata raporları", "Crash dumps and error reports"), new("Sorun giderme için gerekmiyorsa", "Unless you need them for troubleshooting"), [@"%LOCALAPPDATA%\CrashDumps", @"%ProgramData%\Microsoft\Windows\WER\ReportArchive", @"%ProgramData%\Microsoft\Windows\WER\ReportQueue", @"%windir%\Minidump"], NeedsAdmin: true),
        new("recycle", new("Geri Dönüşüm Kutusu", "Recycle Bin"), new("Silinen dosyalar kalıcı olarak kaldırılır", "Deleted files are removed permanently"), [], Recommended: false),
    ];

    /// <summary>Expands env vars and "*" segments to existing files and directories.</summary>
    public static IEnumerable<string> Resolve(string pattern)
    {
        var path = Environment.ExpandEnvironmentVariables(pattern);
        var parts = path.Split('\\');
        IEnumerable<string> current = [parts[0] + "\\"];
        for (var i = 1; i < parts.Length; i++)
        {
            var seg = parts[i];
            var last = i == parts.Length - 1;
            current = current.SelectMany(dir =>
            {
                try
                {
                    if (!Directory.Exists(dir))
                    {
                        return Enumerable.Empty<string>();
                    }

                    if (!seg.Contains('*', StringComparison.Ordinal))
                    {
                        var p = Path.Combine(dir, seg);
                        return Directory.Exists(p) || (last && File.Exists(p)) ? [p] : Enumerable.Empty<string>();
                    }

                    return last ? Directory.EnumerateFileSystemEntries(dir, seg) : Directory.EnumerateDirectories(dir, seg);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    return Enumerable.Empty<string>();
                }
            }).ToList();
        }

        return current;
    }

    private static IEnumerable<FileInfo> Files(CleanTarget t)
    {
        foreach (var root in t.Paths.SelectMany(Resolve))
        {
            if (File.Exists(root))
            {
                yield return new FileInfo(root);
                continue;
            }

            IEnumerable<FileInfo> files;
            try
            {
                files = new DirectoryInfo(root).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }).ToList();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                continue;
            }

            foreach (var f in files)
            {
                yield return f;
            }
        }
    }

    public static CleanScan Scan(CleanTarget t)
    {
        if (t.Id == "recycle")
        {
            var (size, count) = RecycleBin.Query();
            return new CleanScan(t, size, (int)count);
        }

        long bytes = 0;
        var n = 0;
        foreach (var f in Files(t))
        {
            try
            {
                bytes += f.Length;
                n++;
            }
            catch (IOException)
            {
            }
        }

        return new CleanScan(t, bytes, n);
    }

    public static CleanResult Clean(CleanTarget t)
    {
        if (t.BlockedByProcess is { } proc && Process.GetProcessesByName(proc).Length > 0)
        {
            return new CleanResult(t, 0, 0, 0, $"{proc} açık / is running");
        }

        if (t.Id == "recycle")
        {
            var (size, count) = RecycleBin.Query();
            return RecycleBin.Empty() ? new CleanResult(t, size, (int)count, 0, null) : new CleanResult(t, 0, 0, (int)count, "Recycle Bin");
        }

        long freed = 0;
        int deleted = 0, skipped = 0;
        foreach (var f in Files(t))
        {
            try
            {
                var len = f.Length;
                if (f.IsReadOnly)
                {
                    f.IsReadOnly = false;
                }

                f.Delete();
                freed += len;
                deleted++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                skipped++; // in use or protected: left alone
            }
        }

        return new CleanResult(t, freed, deleted, skipped, null);
    }

    private static class RecycleBin
    {
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct QueryInfo
        {
            public int Size;
            public long Bytes;
            public long Items;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(string? root, ref QueryInfo info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);

        public static (long Bytes, long Items) Query()
        {
            var q = new QueryInfo { Size = Marshal.SizeOf<QueryInfo>() };
            return SHQueryRecycleBin(null, ref q) == 0 ? (q.Bytes, q.Items) : (0, 0);
        }

        // SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND
        public static bool Empty() => SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4) is 0 or unchecked((int)0x8000FFFF);
    }
}
