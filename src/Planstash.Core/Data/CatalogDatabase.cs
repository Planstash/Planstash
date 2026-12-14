using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Planstash.Core.Backups;
using Planstash.Core.Data.Sqlite;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

/// <summary>The catalog file: upgraded when opened, then a short-lived context per operation.</summary>
internal sealed class CatalogDatabase
{
    private readonly DbContextOptions<PlanstashDbContext> _options;

    private readonly AgentSession? _session;

    public CatalogDatabase(string path, AgentSession? session = null)
    {
        _session = session;
        FilePath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        Upgrade();
        // DefaultTimeout is how long Microsoft.Data.Sqlite retries a locked database.
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = FilePath,
            DefaultTimeout = 5,
            Pooling = false,
            ForeignKeys = true,
        }.ToString();
        _options = new DbContextOptionsBuilder<PlanstashDbContext>().UseSqlite(connectionString).Options;
    }

    public string FilePath { get; }

    public PlanstashDbContext Open()
    {
        // Another, newer installation may have upgraded the file since this process started.
        SchemaUpgrader.VersionOf(FilePath);
        var db = new PlanstashDbContext(_options);
        if (_session is not null) db.Scope = Profiles.Scope(db, _session);
        return db;
    }

    /// <summary>
    /// Runs a change in one transaction. SQLite takes the write lock at its start, so what is read inside
    /// cannot change before the change is saved.
    /// </summary>
    public T Write<T>(Func<PlanstashDbContext, T> change)
    {
        try
        {
            using var db = Open();
            using var transaction = db.Database.BeginTransaction();
            var result = change(db);
            db.SaveChanges();
            transaction.Commit();
            return result;
        }
        catch (Exception e) when (IsBusy(e))
        {
            throw new PlanstashException("busy", "The catalog is busy. Try again.", retryable: true);
        }
    }

    public static bool IsBusy(Exception e) =>
        e is SqliteException { SqliteErrorCode: 5 or 6 } || e.InnerException is SqliteException { SqliteErrorCode: 5 or 6 };

    private void Upgrade()
    {
        if (SchemaUpgrader.VersionOf(FilePath) == SchemaUpgrader.Version) return;

        var backups = new BackupStore(FilePath);
        // One process upgrades; the others wait and then find nothing left to do.
        using var gate = backups.Lock(TimeSpan.FromSeconds(30));
        var version = SchemaUpgrader.VersionOf(FilePath);
        if (version == SchemaUpgrader.Version) return;
        if (version > 0) backups.Create(BackupReason.PreMigrate);
        SchemaUpgrader.Upgrade(FilePath);
    }
}
