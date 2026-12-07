namespace Planstash.Core.Models;

public static class BackupReason
{
    public const string Manual = "manual";
    public const string Daily = "daily";
    public const string PreMigrate = "pre-migrate";
    public const string PreRestore = "pre-restore";
}
