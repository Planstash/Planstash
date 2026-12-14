namespace Planstash.Core.Models;

/// <summary>
/// What an agent needs before it continues a plan, bounded in size. Truncated is true when any list or text was cut.
/// </summary>
/// <param name="Work">The newest progress and decision notes, newest first.</param>
/// <param name="Git">Commits and changed files of the claimed branch or worktree; null when Git cannot tell.</param>
/// <param name="Dependencies">Plans this one waits for that left a handoff.</param>
/// <param name="Changes">The text changed since this agent last read the plan.</param>
public sealed record ResumePack(
    IReadOnlyList<PlanNote> Work,
    ClaimGit? Git,
    IReadOnlyList<RelatedPlan> Dependencies,
    PlanChanges? Changes,
    bool Truncated);
