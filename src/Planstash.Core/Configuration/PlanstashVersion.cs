using System.Reflection;
using Planstash.Core.Data.Sqlite;

namespace Planstash.Core.Configuration;

/// <summary>The one version number, set in Directory.Build.props, and the catalog schema this build writes.</summary>
public static class PlanstashVersion
{
    public static string Current { get; } =
        typeof(PlanstashVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion.Split('+')[0];

    public static int Schema => SchemaUpgrader.Version;

    /// <summary>What `planstash --version` prints; the doctor compares installations with it.</summary>
    public static string Line => $"planstash {Current} (schema {Schema})";
}
