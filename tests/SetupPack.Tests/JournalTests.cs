using FluentAssertions;
using SetupPack.Backup;

namespace SetupPack.Tests;

public class JournalTests
{
    [Fact]
    public void Records_and_reverts_in_reverse_order()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sp-{Guid.NewGuid():N}.db");
        using (var j = new ChangeJournal(path))
        {
            var a = j.Record("s", "t1", "registry", "HKCU/X|A", "{}", "1");
            var b = j.Record("s", "t2", "service", "Fax", "3", "4");
            j.Active().Select(e => e.Id).Should().Equal(b, a);
            j.MarkReverted(b);
            j.Active().Should().ContainSingle().Which.TweakId.Should().Be("t1");
            j.All().Should().HaveCount(2);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(path);
    }
}
