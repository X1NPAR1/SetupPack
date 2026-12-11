using FluentAssertions;
using SetupPack.Backup;

namespace SetupPack.Tests;

public sealed class UserDataBackupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sp-ub-" + Guid.NewGuid().ToString("N"));

    public UserDataBackupTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task Copies_verifies_then_only_changed_files_on_second_run()
    {
        var docs = Path.Combine(_root, "Docs");
        Directory.CreateDirectory(Path.Combine(docs, "sub"));
        File.WriteAllText(Path.Combine(docs, "a.txt"), "hello");
        File.WriteAllBytes(Path.Combine(docs, "sub", "b.bin"), Enumerable.Range(0, 300_000).Select(i => (byte)i).ToArray());
        var dest = Path.Combine(_root, "Dest");
        var src = new[] { new BackupSource("documents", docs) };

        var r1 = await UserDataBackup.RunAsync(src, dest);
        r1.Copied.Should().Be(2);
        r1.Failed.Should().Be(0);
        var copy = Path.Combine(r1.Destination, "documents", "sub", "b.bin");
        File.ReadAllBytes(copy).Should().Equal(File.ReadAllBytes(Path.Combine(docs, "sub", "b.bin")));
        Directory.EnumerateFiles(r1.Destination, "*.sptmp", SearchOption.AllDirectories).Should().BeEmpty();

        var r2 = await UserDataBackup.RunAsync(src, dest);
        r2.Copied.Should().Be(0);
        r2.Unchanged.Should().Be(2);

        File.WriteAllText(Path.Combine(docs, "a.txt"), "hello world");
        var r3 = await UserDataBackup.RunAsync(src, dest);
        r3.Copied.Should().Be(1);
        File.ReadAllText(Path.Combine(r3.Destination, "documents", "a.txt")).Should().Be("hello world");
        File.Exists(Path.Combine(docs, "a.txt")).Should().BeTrue("the source is never touched");
    }

    [Fact]
    public async Task Cancel_stops_the_backup()
    {
        var docs = Path.Combine(_root, "Docs");
        Directory.CreateDirectory(docs);
        for (var i = 0; i < 20; i++)
        {
            File.WriteAllText(Path.Combine(docs, $"{i}.txt"), new string('x', 1000));
        }

        using var cts = new CancellationTokenSource();
        var p = new SyncProgress(x =>
        {
            if (x.Files >= 3)
            {
                cts.Cancel();
            }
        });
        var act = () => UserDataBackup.RunAsync([new BackupSource("documents", docs)], Path.Combine(_root, "Dest"), p, cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void Default_sources_exist_on_this_machine() =>
        UserDataBackup.DefaultSources().Should().Contain(s => s.Id == "documents").And.OnlyContain(s => Directory.Exists(s.Path));

    /// <summary>Reports on the calling thread (Progress&lt;T&gt; posts to the thread pool, too late for a deterministic test).</summary>
    private sealed class SyncProgress(Action<UserBackupProgress> report) : IProgress<UserBackupProgress>
    {
        public void Report(UserBackupProgress value) => report(value);
    }
}
