namespace Planstash.Core.Models;

/// <summary>Two claimed plans of one repository whose work changed some of the same files.</summary>
public sealed record PlanOverlap(
    long RepoId, string Repo, string FirstId, string FirstOwner, string SecondId, string SecondOwner,
    IReadOnlyList<string> SharedFiles, int SharedCount);
