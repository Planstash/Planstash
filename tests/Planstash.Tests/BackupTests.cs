using Microsoft.Data.Sqlite;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class BackupTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-backup-").FullName;
    private readonly string _database;
    private readonly TestCatalog _catalog;

    public BackupTests()
    {
        _database = Path.Combine(_temp, "data", "planstash.db");
        _catalog = new TestCatalog(_database);
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private static SqliteConnection Connect(string path)
    {
        var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        return connection;
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static string Code(Action action) => Assert.Throws<PlanstashException>(action).Code;

    [Fact]
    public void ABackupHoldsOnlyCommittedWorkAndIsPrivate()
    {
        _catalog.Plans.SavePlan("Committed", "x");
        using var writer = Connect(_database);
        using var transaction = writer.BeginTransaction();
        using (var command = writer.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "UPDATE plans SET title = 'Uncommitted'";
            command.ExecuteNonQuery();
        }

        var backup = _catalog.Backups.Create();

        using var copy = Connect(backup.Path);
        Assert.Equal("Committed", Scalar(copy, "SELECT title FROM plans"));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(backup.Path));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(_catalog.Backups.Folder));
        }
    }

    [Fact]
    public void RestoreBringsBackThePastWithoutClaimsAndNeverReusesIds()
    {
        var kept = _catalog.Plans.SavePlan("Kept", "x");
        _catalog.Claims.Claim(kept.Id, new("session"), "mcp:codex");
        var backup = _catalog.Backups.Create();
        var later = _catalog.Plans.SavePlan("Later", "x");
        var sequence = _catalog.Repositories.ChangeSequence();

        _catalog.Backups.Restore(backup.Name);

        var plan = Assert.Single(_catalog.Plans.AllPlans());
        Assert.Equal(("Kept", (PlanClaim?)null), (plan.Title, plan.Claim));
        Assert.True(_catalog.Repositories.ChangeSequence() > sequence);
        Assert.NotEqual(later.Id, _catalog.Plans.SavePlan("New", "x").Id);
        Assert.Contains(_catalog.Backups.List(), b => b.Reason == BackupReason.PreRestore);
    }

    [Fact]
    public void UnusableAndNewerBackupsLeaveTheCatalogAlone()
    {
        _catalog.Plans.SavePlan("Safe", "x");
        var garbage = Path.Combine(_temp, "garbage.db");
        File.WriteAllText(garbage, "not a database");
        Assert.Equal("invalid_input", Code(() => _catalog.Backups.Restore(garbage)));

        var newer = _catalog.Backups.Create();
        using (var connection = Connect(newer.Path)) Scalar(connection, "PRAGMA user_version = 999");
        Assert.Equal("upgrade_required", Code(() => _catalog.Backups.Restore(newer.Name)));

        Assert.Equal("Safe", Assert.Single(_catalog.Plans.AllPlans()).Title);
    }

    [Fact]
    public void RestoreGivesUpWhileAnotherProcessIsWriting()
    {
        _catalog.Plans.SavePlan("Old", "x");
        var backup = _catalog.Backups.Create();
        _catalog.Plans.SavePlan("Current", "x");
        using (var writer = Connect(_database))
        {
            using var transaction = writer.BeginTransaction();
            Assert.Equal("busy", Code(() => _catalog.Backups.Restore(backup.Name)));
        }
        Assert.Equal(2, _catalog.Plans.AllPlans().Count);
    }

    [Fact]
    public void AnOpenReaderKeepsItsSnapshotWhileTheCatalogIsRestored()
    {
        _catalog.Plans.SavePlan("Old", "x");
        var backup = _catalog.Backups.Create();
        _catalog.Plans.SavePlan("Current", "x");
        using var reader = Connect(_database);
        using var transaction = reader.BeginTransaction(deferred: true);
        using var command = reader.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) FROM plans";
        Assert.Equal(2L, command.ExecuteScalar());

        _catalog.Backups.Restore(backup.Name);

        Assert.Equal(2L, command.ExecuteScalar());
        Assert.Single(_catalog.Plans.AllPlans());
    }

    [Fact]
    public void OneDailyBackupADayAndSevenAreKept()
    {
        _catalog.Backups.TryCreateDaily();
        _catalog.Backups.TryCreateDaily();
        Assert.Single(_catalog.Backups.List(), b => b.Reason == BackupReason.Daily);

        for (var day = 1; day <= 9; day++)
            File.WriteAllText(Path.Combine(_catalog.Backups.Folder, $"planstash-2000010{day}T000000Z-daily.db"), "");
        foreach (var today in _catalog.Backups.List().Where(b => b.CreatedAtUtc.Year > 2000)) File.Delete(today.Path);
        var manual = _catalog.Backups.Create();

        _catalog.Backups.TryCreateDaily();

        Assert.Equal(7, _catalog.Backups.List().Count(b => b.Reason == BackupReason.Daily));
        Assert.True(File.Exists(manual.Path));
    }

    [Fact]
    public void AnOlderCatalogIsBackedUpBeforeItIsUpgradedAndANewOneIsNot()
    {
        Assert.Empty(_catalog.Backups.List());
        var old = Path.Combine(_temp, "old", "planstash.db");
        using (var first = new TestCatalog(old)) first.Plans.SavePlan("Before", "x");
        using (var connection = Connect(old))
            Scalar(connection, "DROP TABLE claim_log; ALTER TABLE roots DROP COLUMN removed_at; ALTER TABLE plans DROP COLUMN tasks_done; ALTER TABLE plans DROP COLUMN tasks_total; PRAGMA user_version = 3");

        using var upgraded = new TestCatalog(old);

        Assert.Equal("Before", Assert.Single(upgraded.Plans.AllPlans()).Title);
        Assert.Equal(BackupReason.PreMigrate, Assert.Single(upgraded.Backups.List()).Reason);
    }

    [Fact]
    public void ABackupIsNotWrittenIntoATrackedFolder()
    {
        var root = Path.Combine(_temp, "code");
        Directory.CreateDirectory(root);
        _catalog.Scans.Scan(root);

        Assert.Equal("invalid_input", Code(() => _catalog.Backups.Create(Path.Combine(root, "copy.db"))));
        var outside = Path.Combine(_temp, "copy.db");
        Assert.Equal(outside, _catalog.Backups.Create(outside).Path);
        Assert.Equal("invalid_input", Code(() => _catalog.Backups.Create(outside)));
    }
}
