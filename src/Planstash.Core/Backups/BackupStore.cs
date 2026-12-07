using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Planstash.Core.Data.Sqlite;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Backups;

/// <summary>
/// The backup folder next to a database. Works on paths only, so that it can run before the schema
/// is upgraded.
/// </summary>
internal sealed partial class BackupStore(string databasePath)
{
    private const string Stamp = "yyyyMMdd'T'HHmmss'Z'";

    private static readonly string[] RequiredTables = ["roots", "repos", "plans", "events", "meta", "__EFMigrationsHistory"];

    // Manual copies are never removed automatically.
    private static readonly Dictionary<string, int> Keep = new(StringComparer.Ordinal)
    {
        [BackupReason.Daily] = 7,
        [BackupReason.PreRestore] = 5,
        [BackupReason.PreMigrate] = 3,
    };

    public string Folder { get; } = Path.Combine(Path.GetDirectoryName(databasePath)!, "backups");

    [GeneratedRegex(@"^planstash-(\d{8}T\d{6}Z)(-\d+)?-(manual|daily|pre-migrate|pre-restore)\.db$")]
    private static partial Regex FileName();

    public BackupInfo Create(string reason)
    {
        EnsureFolder();
        var now = DateTime.UtcNow;
        var stamp = now.ToString(Stamp, CultureInfo.InvariantCulture);
        var path = Path.Combine(Folder, $"planstash-{stamp}-{reason}.db");
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(Folder, $"planstash-{stamp}-{i}-{reason}.db");

        CopyTo(path);
        Prune(reason);
        return new(Path.GetFileName(path), path, now, reason, new FileInfo(path).Length);
    }

    /// <summary>Writes a verified copy of the live database to a new file, atomically.</summary>
    public void CopyTo(string target)
    {
        var staged = $"{target}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var connection = Connect(databasePath, SqliteOpenMode.ReadWrite))
                // VACUUM INTO reads one consistent snapshot, including what is still in the WAL.
                connection.Execute("VACUUM INTO $target", null, ("$target", staged));
            Restrict(staged);
            Verify(staged);
            File.Move(staged, target);
        }
        finally
        {
            File.Delete(staged);
        }
    }

    /// <summary>The schema version of a usable backup; throws otherwise.</summary>
    public static long Verify(string path)
    {
        try
        {
            using var connection = Connect(path, SqliteOpenMode.ReadOnly);
            if (connection.Scalar<string>("PRAGMA integrity_check") != "ok") throw Unusable(path);
            var version = connection.Scalar<long>("PRAGMA user_version");
            if (version > SchemaUpgrader.Version)
                throw new PlanstashException("upgrade_required", "The backup was made by a newer Planstash. Update this installation.");
            var tables = connection.Query("SELECT name FROM sqlite_master WHERE type = 'table'", r => r.GetString(0));
            return version > 0 && RequiredTables.All(tables.Contains) ? version : throw Unusable(path);
        }
        catch (SqliteException)
        {
            throw Unusable(path);
        }
    }

    public List<BackupInfo> List() => !Directory.Exists(Folder)
        ? []
        : new DirectoryInfo(Folder).EnumerateFiles("planstash-*.db")
            .Select(file => (File: file, Match: FileName().Match(file.Name)))
            .Where(x => x.Match.Success)
            .Select(x => new BackupInfo(x.File.Name, x.File.FullName,
                DateTime.ParseExact(x.Match.Groups[1].Value, Stamp, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
                x.Match.Groups[3].Value, x.File.Length))
            .OrderByDescending(b => b.CreatedAtUtc)
            .ThenByDescending(b => File.GetLastWriteTimeUtc(b.Path))
            .ToList();

    /// <summary>Held by one process at a time. Waits up to <paramref name="wait"/>.</summary>
    public IDisposable Lock(TimeSpan wait)
    {
        EnsureFolder();
        var deadline = DateTime.UtcNow + wait;
        while (true)
        {
            try
            {
                return new FileStream(Path.Combine(Folder, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(100);
            }
        }
    }

    public void EnsureFolder()
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(Folder);
            return;
        }
        const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Directory.CreateDirectory(Folder, owner);
        File.SetUnixFileMode(Folder, owner);
    }

    public static void Restrict(string path)
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private void Prune(string reason)
    {
        if (!Keep.TryGetValue(reason, out var keep)) return;
        foreach (var old in List().Where(b => b.Reason == reason).Skip(keep)) File.Delete(old.Path);
    }

    private static SqliteConnection Connect(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, DefaultTimeout = 5, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static PlanstashException Unusable(string path) =>
        new("invalid_input", $"{path} is not a usable Planstash backup.");
}
