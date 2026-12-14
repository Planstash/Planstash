namespace Planstash.Core.Models;

/// <summary>
/// Another claimed plan in the same repository whose work changed some of the same files as this plan's.
/// SharedFiles is capped; SharedCount is the full number.
/// </summary>
public sealed record PlanConflict(
    string PlanId, string Title, string Owner, string SessionLabel, IReadOnlyList<string> SharedFiles, int SharedCount);
