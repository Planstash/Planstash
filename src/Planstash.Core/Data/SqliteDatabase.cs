using Microsoft.Data.Sqlite;
using Planstash.Core.Exceptions;

namespace Planstash.Core.Data;

/// <summary>Connection factory and schema for the local SQLite catalog.</summary>
internal sealed class SqliteDatabase
{
    private const int SchemaVersion = 4;
    private readonly string _connectionString;

    public SqliteDatabase(string path)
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
            CREATE TABLE IF NOT EXISTS plan_claims (
                plan_id INTEGER PRIMARY KEY REFERENCES plans(id), token TEXT NOT NULL, actor TEXT NOT NULL,
                session_label TEXT NOT NULL, branch TEXT, worktree TEXT, head_commit TEXT,
                claimed_at TEXT NOT NULL, expires_at TEXT NOT NULL, ttl_minutes INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS plan_notes (
                id INTEGER PRIMARY KEY, plan_id INTEGER NOT NULL REFERENCES plans(id), at TEXT NOT NULL,
                actor TEXT NOT NULL, session_label TEXT, kind TEXT NOT NULL, body TEXT NOT NULL,
                branch TEXT, head_commit TEXT);
            CREATE INDEX IF NOT EXISTS plan_notes_plan ON plan_notes(plan_id, id);
            CREATE TABLE IF NOT EXISTS claim_log (
                id INTEGER PRIMARY KEY, plan_id INTEGER NOT NULL REFERENCES plans(id), at TEXT NOT NULL,
                actor TEXT NOT NULL, session_label TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS scan_lease (root_id INTEGER PRIMARY KEY, owner TEXT NOT NULL, expires_at INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value INTEGER NOT NULL);
            INSERT OR IGNORE INTO meta VALUES ('change_seq', 0);
            """, tx: tx);
        // A removed folder is hidden, not deleted, so that its history stays.
        if (connection.Scalar<long>("SELECT COUNT(*) FROM pragma_table_info('roots') WHERE name = 'removed_at'", tx) == 0)
            connection.Execute("ALTER TABLE roots ADD COLUMN removed_at TEXT", tx: tx);
        connection.Execute($"PRAGMA user_version = {SchemaVersion}", tx: tx);
        tx.Commit();
    }
}
