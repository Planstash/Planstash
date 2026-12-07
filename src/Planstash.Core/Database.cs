using Microsoft.Data.Sqlite;

namespace Planstash.Core;

internal sealed class Database
{
    private const int SchemaVersion = 2;
    private readonly string _connectionString;

    public Database(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        // DefaultTimeout is how long Microsoft.Data.Sqlite retries a locked database.
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5, Pooling = false }.ToString();
        Initialize();
    }

    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        connection.Execute("PRAGMA foreign_keys = ON");
        return connection;
    }

    private void Initialize()
    {
        using var connection = Open();
        var version = connection.Scalar<long>("PRAGMA user_version");
        if (version > SchemaVersion)
            throw new PlanstashException("upgrade_required", "The catalog was written by a newer Planstash. Update this installation.");
        if (version == SchemaVersion) return;

        connection.Execute("PRAGMA journal_mode = WAL");
        using var tx = connection.BeginTransaction();
        connection.Execute("""
            CREATE TABLE IF NOT EXISTS roots (
                id INTEGER PRIMARY KEY, path TEXT NOT NULL UNIQUE,
                last_attempt_at TEXT, last_success_at TEXT, last_error TEXT);
            CREATE TABLE IF NOT EXISTS repos (
                id INTEGER PRIMARY KEY, root_id INTEGER NOT NULL REFERENCES roots(id),
                path TEXT NOT NULL UNIQUE, rel_path TEXT NOT NULL, name TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS plans (
                id INTEGER PRIMARY KEY AUTOINCREMENT, repo_id INTEGER REFERENCES repos(id),
                source TEXT NOT NULL, title TEXT NOT NULL, rel_path TEXT, markdown TEXT,
                content_hash TEXT, size INTEGER, mtime INTEGER,
                file_status TEXT, local_status TEXT, local_snapshot TEXT,
                availability TEXT NOT NULL DEFAULT 'ok', revision INTEGER NOT NULL DEFAULT 1,
                updated_at TEXT NOT NULL, request_id TEXT UNIQUE, request_hash TEXT);
            CREATE UNIQUE INDEX IF NOT EXISTS plans_file ON plans(repo_id, rel_path) WHERE source = 'file';
            CREATE TABLE IF NOT EXISTS events (
                id INTEGER PRIMARY KEY, plan_id INTEGER NOT NULL REFERENCES plans(id),
                at TEXT NOT NULL, from_status TEXT, to_status TEXT NOT NULL, actor TEXT NOT NULL, note TEXT);
            CREATE TABLE IF NOT EXISTS accesses (
                id INTEGER PRIMARY KEY, plan_id INTEGER NOT NULL REFERENCES plans(id),
                at TEXT NOT NULL, actor TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS accesses_plan ON accesses(plan_id, id);
            CREATE TABLE IF NOT EXISTS scan_lease (root_id INTEGER PRIMARY KEY, owner TEXT NOT NULL, expires_at INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value INTEGER NOT NULL);
            INSERT OR IGNORE INTO meta VALUES ('change_seq', 0);
            """, tx: tx);
        connection.Execute($"PRAGMA user_version = {SchemaVersion}", tx: tx);
        tx.Commit();
    }
}

internal static class Sql
{
    public static SqliteCommand Command(this SqliteConnection connection, string sql, SqliteTransaction? tx, params (string, object?)[] args)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = tx;
        foreach (var (name, value) in args) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    public static int Execute(this SqliteConnection c, string sql, SqliteTransaction? tx = null, params (string, object?)[] args)
    {
        using var command = c.Command(sql, tx, args);
        return command.ExecuteNonQuery();
    }

    public static T? Scalar<T>(this SqliteConnection c, string sql, SqliteTransaction? tx = null, params (string, object?)[] args)
    {
        using var command = c.Command(sql, tx, args);
        return command.ExecuteScalar() is { } value and not DBNull ? (T)value : default;
    }

    public static List<T> Query<T>(this SqliteConnection c, string sql, Func<SqliteDataReader, T> map, SqliteTransaction? tx = null, params (string, object?)[] args)
    {
        using var command = c.Command(sql, tx, args);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }

    public static string? Text(this SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    public static long? Long(this SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i);

    public static string Now() => DateTime.UtcNow.ToString("O");

    public static void Touch(this SqliteConnection c, SqliteTransaction tx) =>
        c.Execute("UPDATE meta SET value = value + 1 WHERE key = 'change_seq'", tx);

    public static void AddEvent(this SqliteConnection c, SqliteTransaction tx, long plan, string? from, string to, string actor, string? note) =>
        c.Execute("INSERT INTO events (plan_id, at, from_status, to_status, actor, note) VALUES ($p, $at, $f, $t, $a, $n)", tx,
            ("$p", plan), ("$at", Now()), ("$f", from), ("$t", to), ("$a", actor), ("$n", note));
}
