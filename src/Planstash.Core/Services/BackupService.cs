using Microsoft.Data.Sqlite;
using Planstash.Core.Abstractions;
using Planstash.Core.Backups;
using Planstash.Core.Data;
using Planstash.Core.Data.Sqlite;
using Planstash.Core.Exceptions;
using Planstash.Core.Files;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class BackupService(CatalogDatabase db, IAccessLog accessLog) : IBackupService
{
    private static readonly TimeSpan RestoreWait = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ReadRetention = TimeSpan.FromDays(90);

    private readonly BackupStore _store = new(db.FilePath);

    public string Folder => _store.Folder;

    public BackupInfo Create(string? targetPath = null)
    {
        if (targetPath is null)
        {
            using var gate = _store.Lock(TimeSpan.FromSeconds(10));
            return _store.Create(BackupReason.Manual);
        }

        var target = Path.GetFullPath(targetPath);
        if (File.Exists(target)) throw Invalid($"{target} already exists.");
        if (!Directory.Exists(Path.GetDirectoryName(target))) throw Invalid($"The folder of {target} does not exist.");
        using (var context = db.Open())
            if (context.Roots.Where(r => r.RemovedAt == null).Select(r => r.Path).AsEnumerable()
                    .Any(root => WorkingDirectory.IsInside(target, root)))
                throw Invalid("A backup is not written into a tracked folder: it could end up in a repository.");
        _store.CopyTo(target);
        return new(Path.GetFileName(target), target, DateTime.UtcNow, BackupReason.Manual, new FileInfo(target).Length);
    }

    public IReadOnlyList<BackupInfo> List() => _store.List();

    public void TryCreateDaily()
    {
        try
        {
            // Another process holding the lock is already doing this.
            using var gate = _store.Lock(TimeSpan.Zero);
            var last = _store.List().FirstOrDefault(b => b.Reason == BackupReason.Daily);
            if (last is null || DateTime.UtcNow - last.CreatedAtUtc >= TimeSpan.FromDays(1))
            {
                _store.Create(BackupReason.Daily);
                // Daily housekeeping runs right after a copy exists.
                accessLog.Prune(ReadRetention);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException or PlanstashException)
        {
            // Tried again at the next start.
        }
    }

    public void Restore(string nameOrPath)
    {
        var source = Resolve(nameOrPath);
        using var gate = _store.Lock(TimeSpan.FromSeconds(10));
        var staged = Path.Combine(_store.Folder, $"restore-{Guid.NewGuid():N}.tmp");
        try
        {
            // Work on a copy: the backup itself stays as it is.
            File.Copy(source, staged);
            BackupStore.Restrict(staged);
            BackupStore.Verify(staged);

            // The copy is brought to the current schema before anything of it is used.
            SchemaUpgrader.Upgrade(staged);

            Replace(staged);
        }
        finally
        {
            foreach (var file in new[] { staged, staged + "-wal", staged + "-shm" }) File.Delete(file);
        }
    }

    // Rows are copied in one write transaction, so nothing can be written between the safety copy and the
    // replacement. The file itself is never swapped, so processes that have it open keep working.
    private void Replace(string staged)
    {
        using var live = Connect(db.FilePath);
        live.Execute("ATTACH DATABASE $path AS restored", null, ("$path", staged));
        using var transaction = BeginWrite(live);
        var sequence = live.Scalar<long>("SELECT value FROM meta WHERE key = 'change_seq'", transaction);
        var lastPlan = live.Scalar<long>("SELECT seq FROM sqlite_sequence WHERE name = 'plans'", transaction);
        _store.Create(BackupReason.PreRestore);

        var tables = live.Query(
            "SELECT name FROM main.sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' AND name <> '__EFMigrationsLock'",
            r => r.GetString(0), transaction);
        foreach (var table in tables)
        {
            var columns = string.Join(", ", live.Query("SELECT name FROM pragma_table_info($table, 'main')",
                r => $"\"{r.GetString(0)}\"", transaction, ("$table", table)));
            live.Execute($"DELETE FROM main.\"{table}\"", transaction);
            live.Execute($"INSERT INTO main.\"{table}\" ({columns}) SELECT {columns} FROM restored.\"{table}\"", transaction);
        }
        live.Execute("DELETE FROM main.sqlite_sequence; INSERT INTO main.sqlite_sequence SELECT name, seq FROM restored.sqlite_sequence", transaction);

        live.Execute("DELETE FROM plan_claims; DELETE FROM scan_lease;", transaction);
        // Open windows notice the change, and ids given out since the backup are never used again.
        live.Execute("UPDATE meta SET value = max(value, $s) + 1 WHERE key = 'change_seq'", transaction, ("$s", sequence));
        if (live.Execute("UPDATE sqlite_sequence SET seq = max(seq, $n) WHERE name = 'plans'", transaction, ("$n", lastPlan)) == 0)
            live.Execute("INSERT INTO sqlite_sequence (name, seq) VALUES ('plans', $n)", transaction, ("$n", lastPlan));
        transaction.Commit();
    }

    private static SqliteTransaction BeginWrite(SqliteConnection connection)
    {
        var deadline = DateTime.UtcNow + RestoreWait;
        while (true)
        {
            try
            {
                return connection.BeginTransaction();
            }
            catch (SqliteException e) when (e.SqliteErrorCode is 5 or 6)
            {
                if (DateTime.UtcNow >= deadline)
                    throw new PlanstashException("busy", "The catalog is in use. Close agents and try again.", retryable: true);
                Thread.Sleep(200);
            }
        }
    }

    private static SqliteConnection Connect(string path)
    {
        var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5, Pooling = false, ForeignKeys = false }.ToString());
        connection.Open();
        return connection;
    }

    private string Resolve(string nameOrPath)
    {
        var path = _store.List().FirstOrDefault(b => b.Name == nameOrPath)?.Path ?? Path.GetFullPath(nameOrPath);
        return File.Exists(path) ? path : throw Invalid($"Backup not found: {nameOrPath}");
    }

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
