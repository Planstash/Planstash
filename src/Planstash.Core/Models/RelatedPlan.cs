namespace Planstash.Core.Models;

/// <summary>
/// A plan on the other end of a dependency, with what its last worker left behind: the note it was closed
/// with and the last handoff (which may carry a branch and commit).
/// </summary>
public sealed record RelatedPlan(
    string Id, string Title, string? Repo, string Status, string? ClosingNote, PlanNote? LastHandoff);
