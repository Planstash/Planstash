namespace Planstash.Core.Models;

/// <summary>When a plan's referenced files say the code has moved past it.</summary>
public static class StalenessRules
{
    /// <summary>Most paths listed by name; the counts are never capped.</summary>
    public const int ListLimit = 10;

    /// <summary>Referenced paths that no longer exist that make a plan possibly outdated on their own.</summary>
    public const int MissingThreshold = 2;

    /// <summary>Missing and changed paths together that make a plan possibly outdated.</summary>
    public const int SignalThreshold = 4;

    public static bool IsOutdated(int missing, int changed) =>
        missing >= MissingThreshold || missing + changed >= SignalThreshold;
}
