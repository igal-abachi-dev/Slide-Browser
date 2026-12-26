using Microsoft.Data.Sqlite;

namespace Slide.Browser.Data;

/// <summary>
/// What Slide remembers, in one small SQLite file: visited pages, bookmarks, open tabs and downloads.
/// Calls run one at a time, in order, off the caller's thread. A failure to write never stops browsing.
/// </summary>
public sealed partial class Store : IAsyncDisposable
{
    private const int SchemaVersion = 1;
    private readonly SqliteConnection _db;
    private readonly Lock _gate = new();
    private Task _last = Task.CompletedTask;
    private bool _closed;

    private Store(SqliteConnection db) => _db = db;

    /// <summary>Opens the file, making it if need be. A damaged one is set aside and replaced.</summary>
    public static Store Open(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var bookmarks = path + ".bookmarks";
        try { return OpenFile(path, bookmarks); }
        catch (SqliteException e) when (e.SqliteErrorCode is 11 or 26) // Corrupt, or not a database.
        {
            foreach (var part in new[] { "-wal", "-shm" }) File.Delete(path + part);
            File.Move(path, path + ".damaged", overwrite: true);
            var fresh = OpenFile(path, bookmarks);
            fresh.RestoreBookmarks();
            return fresh;
        }
    }

    private static Store OpenFile(string path, string bookmarks)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        try
        {
            db.Open();
            var store = new Store(db) { _bookmarkFile = bookmarks };
            store.Prepare();
            return store;
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    private void Prepare()
    {
        // What is deleted is overwritten, so clearing history really clears it.
        Execute("PRAGMA busy_timeout=3000; PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA secure_delete=ON;");
        if (Scalar("PRAGMA user_version") >= SchemaVersion) return;
        Execute($"""
            BEGIN;
            CREATE TABLE pages(id INTEGER PRIMARY KEY, url TEXT NOT NULL UNIQUE, title TEXT NOT NULL,
              visits INTEGER NOT NULL, last_visit INTEGER NOT NULL, bookmarked INTEGER NOT NULL DEFAULT 0) STRICT;
            CREATE INDEX pages_recent ON pages(last_visit);
            CREATE TABLE tabs(position INTEGER PRIMARY KEY, url TEXT NOT NULL, title TEXT NOT NULL,
              active INTEGER NOT NULL) STRICT;
            CREATE TABLE downloads(id INTEGER PRIMARY KEY, url TEXT NOT NULL, path TEXT NOT NULL,
              bytes INTEGER NOT NULL, finished INTEGER) STRICT;
            PRAGMA user_version={SchemaVersion};
            COMMIT;
            """);
    }

    private SqliteCommand Command(string sql, params ReadOnlySpan<(string Name, object Value)> values)
    {
        var command = _db.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        return command;
    }

    private void Execute(string sql, params ReadOnlySpan<(string Name, object Value)> values)
    {
        using var command = Command(sql, values);
        command.ExecuteNonQuery();
    }

    private long Scalar(string sql, params ReadOnlySpan<(string Name, object Value)> values)
    {
        using var command = Command(sql, values);
        return command.ExecuteScalar() as long? ?? 0;
    }

    private Task<T> Run<T>(Func<T> work, T otherwise)
    {
        T Safely()
        {
            if (_closed) return otherwise;
            try { return work(); }
            catch (SqliteException) { return otherwise; } // A full disk, say.
        }
        lock (_gate)
        {
            var next = _last.ContinueWith(_ => Safely(), CancellationToken.None, TaskContinuationOptions.None,
                TaskScheduler.Default);
            _last = next;
            return next;
        }
    }

    private Task Run(Action work) => Run(() => { work(); return true; }, false);

    public async ValueTask DisposeAsync()
    {
        await Run(() =>
        {
            _closed = true;
            _db.Dispose();
        }).ConfigureAwait(false);
    }
}
