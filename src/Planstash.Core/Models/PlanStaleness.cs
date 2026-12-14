namespace Planstash.Core.Models;

/// <summary>
/// How far the code has moved past an open or in-progress plan. Referenced counts the repository paths the plan
/// names that resolve inside its repository. Changed counts those that still exist and were committed to after the
/// plan's text last changed. The path lists are capped at <see cref="StalenessRules.ListLimit"/>.
/// </summary>
public sealed record PlanStaleness(
    int Referenced, int Missing, int Changed, IReadOnlyList<string> MissingPaths, IReadOnlyList<string> ChangedPaths)
{
    public bool MayBeOutdated => StalenessRules.IsOutdated(Missing, Changed);
}
