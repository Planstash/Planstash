namespace Planstash.Core.Models;

/// <summary>One thing that happened to a plan. IsHidden marks plans of a removed folder.</summary>
public sealed record ActivityEntry(
    string At,
    string Actor,
    string Kind,
    string PlanId,
    string PlanTitle,
    long? RepoId,
    string? Repo,
    string? From,
    string? To,
    string? Detail,
    bool IsHidden);
