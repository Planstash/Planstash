using Planstash.Core.Models;

namespace Planstash.Core.Updates;

public static class UpdateSchedule
{
    /// <summary>Setting PLANSTASH_NO_UPDATE_CHECK=1 turns automatic checks off, whatever the preference.</summary>
    public static bool DisabledByEnvironment => Environment.GetEnvironmentVariable("PLANSTASH_NO_UPDATE_CHECK") == "1";

    public static bool IsDue(string interval, DateTime? lastCheckUtc, DateTime nowUtc, bool atStartup) => interval switch
    {
        UpdateInterval.Startup => atStartup,
        UpdateInterval.Daily => lastCheckUtc is null || nowUtc - lastCheckUtc >= TimeSpan.FromDays(1),
        UpdateInterval.Weekly => lastCheckUtc is null || nowUtc - lastCheckUtc >= TimeSpan.FromDays(7),
        _ => false,
    };
}
