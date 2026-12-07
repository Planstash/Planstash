using Microsoft.Data.Sqlite;
using Planstash.Core.Backups;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

/// <summary>Connection factory for the local SQLite catalog.</summary>
internal sealed class SqliteDatabase
{
    private readonly string _connectionString;

    public SqliteDatabase(string path)
    {
        FilePath = System.IO.Path.GetFullPath(path);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
        // DefaultTimeout is how long Microsoft.Data.Sqlite retries a locked database.
        _connectionString = new SqliteConnectionStringBuilder { DataSource = FilePath, DefaultTimeout = 5, Pooling = false }.ToString();
        Initialize();
    }

    public string FilePath { get; }

    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        connection.Execute("PRAGMA foreign_keys = ON");
        return connection;
    }

    private void Initialize()
    {
        if (CurrentVersion() == SchemaMigrator.Version) return;

        var backups = new BackupStore(FilePath);
        // One process upgrades; the others wait and then find nothing left to do.
        using var gate = backups.Lock(TimeSpan.FromSeconds(30));
        var version = CurrentVersion();
        if (version == SchemaMigrator.Version) return;
        if (version > 0) backups.Create(BackupReason.PreMigrate);

        using var connection = Open();
        SchemaMigrator.Migrate(connection);
    }

    private long CurrentVersion()
    {
        using var connection = Open();
        var version = connection.Scalar<long>("PRAGMA user_version");
        return version <= SchemaMigrator.Version
            ? version
            : throw new PlanstashException("upgrade_required", "The catalog was written by a newer Planstash. Update this installation.");
    }
}
