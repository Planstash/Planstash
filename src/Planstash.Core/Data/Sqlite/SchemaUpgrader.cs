using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Planstash.Core.Exceptions;

namespace Planstash.Core.Data.Sqlite;

/// <summary>
/// Applies the EF migrations to a database file. The version is also kept in user_version, so that an older
/// installation refuses a newer catalog without knowing its migrations.
/// </summary>
internal static class SchemaUpgrader
{
    // Pre-release builds numbered their schemas up to 6; counting on from there keeps them out.
    private const int VersionBeforeMigrations = 6;

    private static readonly Lazy<int> Current = new(() =>
    {
        using var context = Context("Data Source=:memory:");
        return VersionBeforeMigrations + context.Database.GetMigrations().Count();
    });

    public static int Version => Current.Value;

    public static long VersionOf(string path)
    {
        using var connection = Connect(path);
        var version = connection.Scalar<long>("PRAGMA user_version");
        return version <= Version
            ? version
            : throw new PlanstashException("upgrade_required", "The catalog was written by a newer Planstash. Update this installation and restart the agent.");
    }

    /// <summary>The caller makes sure only one process upgrades a file at a time.</summary>
    public static void Upgrade(string path)
    {
        if (VersionOf(path) == Version) return;

        using (var context = Context(ConnectionString(path)))
        {
            // A process killed while migrating leaves EF's lock behind, which would block every later start.
            context.Database.ExecuteSqlRaw("DROP TABLE IF EXISTS __EFMigrationsLock");
            context.Database.Migrate();
        }

        using var connection = Connect(path);
        connection.Execute("PRAGMA journal_mode = WAL");
        connection.Execute($"PRAGMA user_version = {Version}");
    }

    private static PlanstashDbContext Context(string connectionString) =>
        new(new DbContextOptionsBuilder<PlanstashDbContext>().UseSqlite(connectionString).Options);

    private static string ConnectionString(string path) =>
        new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5, Pooling = false }.ToString();

    private static SqliteConnection Connect(string path)
    {
        var connection = new SqliteConnection(ConnectionString(path));
        connection.Open();
        return connection;
    }
}
