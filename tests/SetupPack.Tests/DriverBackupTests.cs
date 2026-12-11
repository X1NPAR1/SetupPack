using FluentAssertions;
using SetupPack.Backup;
using SetupPack.Core.Abstractions;

namespace SetupPack.Tests;

public sealed class DriverBackupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sp-drv-" + Guid.NewGuid().ToString("N"));

    public DriverBackupTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private sealed class RecordingRunner(int exitCode) : IProcessRunner
    {
        public List<string> Calls { get; } = [];

        public Task<ProcessResult> RunAsync(string file, string args, Action<string>? onLine = null, CancellationToken ct = default)
        {
            Calls.Add(file + " " + args);
            return Task.FromResult(new ProcessResult(exitCode, "done", string.Empty));
        }
    }

    [Fact]
    public void Lists_only_exports_that_contain_drivers_newest_first()
    {
        var older = Directory.CreateDirectory(Path.Combine(_root, "20260101-100000", "drivers", "net.inf_amd64_1"));
        File.WriteAllText(Path.Combine(older.FullName, "net.inf"), "x");
        File.WriteAllText(Path.Combine(older.FullName, "net.sys"), new string('a', 100));
        Directory.SetCreationTime(Path.Combine(_root, "20260101-100000", "drivers"), new DateTime(2026, 1, 1));
        var newer = Directory.CreateDirectory(Path.Combine(_root, "20260202-100000", "drivers", "gpu.inf_amd64_2"));
        File.WriteAllText(Path.Combine(newer.FullName, "gpu.inf"), "x");
        File.WriteAllText(Path.Combine(newer.FullName, "gpu2.inf"), "x");
        Directory.CreateDirectory(Path.Combine(_root, "20260303-100000", "drivers")); // empty export: skipped

        var list = BackupService.ListDriverBackups(_root);
        list.Should().HaveCount(2);
        list[0].Packages.Should().Be(2);
        list[1].Packages.Should().Be(1);
        list[1].Bytes.Should().Be(101);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(3010, true)]
    [InlineData(259, true)]
    [InlineData(5, false)]
    public async Task Restore_runs_pnputil_on_every_inf_in_subfolders(int exit, bool ok)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, "s", "drivers")).FullName;
        var runner = new RecordingRunner(exit);
        var r = await new BackupService(runner, null!).RestoreDriversAsync(dir);
        r.Success.Should().Be(ok);
        runner.Calls.Should().ContainSingle().Which.Should().Be($"pnputil.exe /add-driver \"{Path.Combine(dir, "*.inf")}\" /subdirs /install");
    }

    /// <summary>Real pnputil round trip: export every driver, find it in the list, reinstall it. Admin only (CI clean VM).</summary>
    [Fact]
    [Trait("Category", "RealSystem")]
    public async Task Real_export_list_restore()
    {
        if (Environment.GetEnvironmentVariable("SP_REAL_ADMIN") != "1")
        {
            return;
        }

        var svc = new BackupService(new SetupPack.Core.Platform.ProcessRunner(), new SetupPack.Core.Platform.WindowsRegistry());
        var session = "sp-test-" + Guid.NewGuid().ToString("N")[..8];
        var export = await svc.ExportDriversAsync(session);
        try
        {
            export.Success.Should().BeTrue(export.Message);
            var listed = BackupService.ListDriverBackups().Should().Contain(b => b.Path == export.Path).Which;
            listed.Packages.Should().BeGreaterThan(0);
            var restore = await svc.RestoreDriversAsync(export.Path!);
            restore.Success.Should().BeTrue(restore.Message);
        }
        finally
        {
            Directory.Delete(Path.Combine(BackupService.BackupRoot, session), recursive: true);
        }
    }

    [Fact]
    public async Task Restore_of_missing_folder_fails_without_running_anything()
    {
        var runner = new RecordingRunner(0);
        var r = await new BackupService(runner, null!).RestoreDriversAsync(Path.Combine(_root, "nope"));
        r.Success.Should().BeFalse();
        runner.Calls.Should().BeEmpty();
    }
}
