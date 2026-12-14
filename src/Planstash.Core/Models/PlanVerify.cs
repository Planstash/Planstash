namespace Planstash.Core.Models;

/// <summary>
/// The definition of done of a plan: its verify command, the last run and whether that run is older than the
/// plan's last change.
/// </summary>
public sealed record PlanVerify(string? Command, VerifyRun? Last, bool Stale);
