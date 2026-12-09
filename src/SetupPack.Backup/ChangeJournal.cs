using Microsoft.Data.Sqlite;

namespace SetupPack.Backup;

public sealed record JournalEntry(
    long Id,
    string SessionId,
    string TweakId,
    string ActionKind,
    string Target,
    string PreviousState,
    string NewState,
    DateTime AppliedAt,
    bool Reverted);

/// <summary>SQLite journal of every system change with the previous state, used for revert.</summary>
public sealed class ChangeJournal : IDisposable
{
    private readonly SqliteConnection _db;

    public ChangeJournal(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _db = new SqliteConnection($"Data Source={path}");
        _db.Open();
        Exec("""
            CREATE TABLE IF NOT EXISTS changes(
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              session TEXT NOT NULL, tweak TEXT NOT NULL, kind TEXT NOT NULL, target TEXT NOT NULL,
              prev TEXT NOT NULL, next TEXT NOT NULL, at TEXT NOT NULL, reverted INTEGER NOT NULL DEFAULT 0);
            """);
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SetupPack", "journal.db");

    public long Record(string sessionId, string tweakId, string kind, string target, string previous, string next)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "INSERT INTO changes(session,tweak,kind,target,prev,next,at) VALUES($s,$t,$k,$g,$p,$n,$a); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$s", sessionId);
        cmd.Parameters.AddWithValue("$t", tweakId);
        cmd.Parameters.AddWithValue("$k", kind);
        cmd.Parameters.AddWithValue("$g", target);
        cmd.Parameters.AddWithValue("$p", previous);
        cmd.Parameters.AddWithValue("$n", next);
        cmd.Parameters.AddWithValue("$a", DateTime.UtcNow.ToString("O"));
        return (long)cmd.ExecuteScalar()!;
    }

    public void MarkReverted(long id)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "UPDATE changes SET reverted=1 WHERE id=$i";
        cmd.Parameters.AddWithValue("$i", id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Active (not reverted) entries, newest first, so revert replays in reverse order.</summary>
    public List<JournalEntry> Active(string? tweakId = null) =>
        Query("SELECT * FROM changes WHERE reverted=0" + (tweakId is null ? string.Empty : " AND tweak=$t") + " ORDER BY id DESC", tweakId);

    public List<JournalEntry> All() => Query("SELECT * FROM changes ORDER BY id DESC", null);

    public void Dispose() => _db.Dispose();

    private List<JournalEntry> Query(string sql, string? tweakId)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        if (tweakId is not null)
        {
            cmd.Parameters.AddWithValue("$t", tweakId);
        }

        using var r = cmd.ExecuteReader();
        var list = new List<JournalEntry>();
        while (r.Read())
        {
            list.Add(new JournalEntry(
                r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
                r.GetString(5), r.GetString(6), DateTime.Parse(r.GetString(7), System.Globalization.CultureInfo.InvariantCulture).ToLocalTime(), r.GetInt64(8) == 1));
        }

        return list;
    }

    private void Exec(string sql)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
