using Microsoft.Data.Sqlite;
using Planstash.Core.Documents;

namespace Planstash.Core.Data;

/// <summary>Creates or upgrades the schema. Safe to run again, and on a copy of a catalog.</summary>
internal static class SchemaMigrator
{
    public const int Version = 6;

    public static void Migrate(SqliteConnection connection)
    {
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
            CREATE TABLE IF NOT EXISTS repo_rules (repo_path TEXT NOT NULL, kind TEXT NOT NULL, pattern TEXT NOT NULL,
                PRIMARY KEY (repo_path, kind, pattern));
            CREATE TABLE IF NOT EXISTS plan_links (
                plan_id INTEGER NOT NULL REFERENCES plans(id), depends_on_id INTEGER NOT NULL REFERENCES plans(id),
                PRIMARY KEY (plan_id, depends_on_id));
            CREATE TABLE IF NOT EXISTS plan_groups (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE COLLATE NOCASE);
            CREATE TABLE IF NOT EXISTS scan_lease (root_id INTEGER PRIMARY KEY, owner TEXT NOT NULL, expires_at INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value INTEGER NOT NULL);
            INSERT OR IGNORE INTO meta VALUES ('change_seq', 0);
            """, tx: tx);
        AddColumn(connection, tx, "plans", "priority", "TEXT NOT NULL DEFAULT 'normal'");
        AddColumn(connection, tx, "plans", "group_id", "INTEGER REFERENCES plan_groups(id)");
        // A removed folder is hidden, not deleted, so that its history stays.
        AddColumn(connection, tx, "roots", "removed_at", "TEXT");
        if (AddColumn(connection, tx, "plans", "tasks_done", "INTEGER NOT NULL DEFAULT 0")
            | AddColumn(connection, tx, "plans", "tasks_total", "INTEGER NOT NULL DEFAULT 0"))
        {
            // Files are read again at the next scan; bodies kept here are counted now.
            connection.Execute("UPDATE plans SET mtime = NULL WHERE source = 'file'", tx: tx);
            foreach (var (id, markdown) in connection.Query("SELECT id, markdown FROM plans WHERE source = 'app'",
                         r => (r.GetInt64(0), r.Text(1) ?? ""), tx))
            {
                var document = PlanDocument.Parse(markdown, "");
                connection.Execute("UPDATE plans SET tasks_done = $d, tasks_total = $t WHERE id = $id", tx,
                    ("$d", document.TasksDone), ("$t", document.TasksTotal), ("$id", id));
            }
        }
        connection.Execute($"PRAGMA user_version = {Version}", tx: tx);
        tx.Commit();
    }

    private static bool AddColumn(SqliteConnection connection, SqliteTransaction tx, string table, string column, string type)
    {
        if (connection.Scalar<long>("SELECT COUNT(*) FROM pragma_table_info($t) WHERE name = $c", tx, ("$t", table), ("$c", column)) > 0)
            return false;
        connection.Execute($"ALTER TABLE {table} ADD COLUMN {column} {type}", tx);
        return true;
    }
}
