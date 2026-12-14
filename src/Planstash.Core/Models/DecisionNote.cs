namespace Planstash.Core.Models;

/// <summary>A decision one session recorded on a plan, with the plan it belongs to.</summary>
public sealed record DecisionNote(
    long NoteId,
    string PlanId,
    string PlanTitle,
    long? RepoId,
    string? Repo,
    string At,
    string Actor,
    string? SessionLabel,
    string Body,
    string? SupersededAt);
