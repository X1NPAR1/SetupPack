using FluentAssertions;
using Xunit.Abstractions;
using SetupPack.Tweaks;

namespace SetupPack.Tests;

public class CleanerTests(ITestOutputHelper output)
{
    [Fact]
    public void Resolves_wildcard_segments()
    {
        var root = Path.Combine(Path.GetTempPath(), "sp-clean-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Profile 1", "Cache", "Cache_Data"));
        Directory.CreateDirectory(Path.Combine(root, "Default", "Cache", "Cache_Data"));
        Directory.CreateDirectory(Path.Combine(root, "Default", "Other"));
        Cleaner.Resolve(root + @"\*\Cache\Cache_Data").Should().HaveCount(2);
        Directory.Delete(root, true);
    }

    [Fact]
    public void Scans_and_cleans_files_but_keeps_folders_and_skips_locked()
    {
        var root = Path.Combine(Path.GetTempPath(), "sp-clean-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        File.WriteAllBytes(Path.Combine(root, "a.tmp"), new byte[1000]);
        File.WriteAllBytes(Path.Combine(root, "sub", "b.tmp"), new byte[500]);
        var lockedPath = Path.Combine(root, "locked.tmp");
        File.WriteAllBytes(lockedPath, new byte[200]);
        var t = new CleanTarget("test", new("t", "t"), new("t", "t"), [root]);

        var scan = Cleaner.Scan(t);
        scan.Bytes.Should().Be(1700);
        scan.Files.Should().Be(3);

        using (File.Open(lockedPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r = Cleaner.Clean(t);
            r.FreedBytes.Should().Be(1500);
            r.Deleted.Should().Be(2);
            r.Skipped.Should().Be(1);
        }

        Directory.Exists(Path.Combine(root, "sub")).Should().BeTrue("folders are kept, only files are removed");
        File.Exists(lockedPath).Should().BeTrue();
        Directory.Delete(root, true);
    }

    [Fact]
    public void Browser_cache_is_not_touched_while_browser_runs()
    {
        var self = System.Diagnostics.Process.GetCurrentProcess().ProcessName;
        var t = new CleanTarget("b", new("b", "b"), new("b", "b"), [Path.GetTempPath()], BlockedByProcess: self);
        var r = Cleaner.Clean(t);
        r.Deleted.Should().Be(0);
        r.Note.Should().Contain(self);
    }

    [Fact]
    [Trait("Category", "RealMachine")]
    public void Real_scan_of_all_targets()
    {
        foreach (var t in Cleaner.Targets)
        {
            var s = Cleaner.Scan(t);
            output.WriteLine($"{t.Id,-16} {s.Bytes / 1048576.0,8:0.0} MB  {s.Files} files");
            s.Bytes.Should().BeGreaterThanOrEqualTo(0);
        }
    }
}
