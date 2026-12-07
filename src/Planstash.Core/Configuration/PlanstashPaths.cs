namespace Planstash.Core.Configuration;

public static class PlanstashPaths
{
    /// <summary>PLANSTASH_DB when set, else the per-user application data folder.</summary>
    public static string DefaultDatabasePath() =>
        Environment.GetEnvironmentVariable("PLANSTASH_DB") is { Length: > 0 } path
            ? path
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
                "Planstash", "planstash.db");
}
