using Microsoft.Data.Sqlite;
using Planstash.Core.Exceptions;

namespace Planstash.Tests;

public sealed class SchemaTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-schema-").FullName;
    private readonly string _database;

    public SchemaTests() => _database = Path.Combine(_temp, "planstash.db");

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private void Execute(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={_database};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    [Fact]
    public void APlanIdIsNeverGivenTwice()
    {
        using var catalog = new TestCatalog(_database);
        var first = catalog.Plans.SavePlan("a", "x").Id;
        Execute("DELETE FROM events; DELETE FROM plans;");

        Assert.NotEqual(first, catalog.Plans.SavePlan("b", "x").Id);
    }

    [Fact]
    public void ACatalogFromANewerVersionIsRefused()
    {
        using (var catalog = new TestCatalog(_database)) catalog.Plans.SavePlan("a", "x");
        Execute("PRAGMA user_version = 999");

        using var reopened = new TestCatalog(_database);

        Assert.Equal("upgrade_required", Assert.Throws<PlanstashException>(() => reopened.Plans.AllPlans()).Code);
    }

    [Fact]
    public void AMigrationLockLeftByAKilledProcessDoesNotBlockTheNextStart()
    {
        Execute("CREATE TABLE __EFMigrationsLock (Id INTEGER PRIMARY KEY, Timestamp TEXT NOT NULL); INSERT INTO __EFMigrationsLock VALUES (1, 'x')");

        using var catalog = new TestCatalog(_database);

        Assert.Equal("PL-1", catalog.Plans.SavePlan("a", "x").Id);
    }
}
