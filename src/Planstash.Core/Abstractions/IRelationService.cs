using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>
/// Dependencies, priority, groups and tags. Kept in the catalog only; being blocked is a warning, not a lock.
/// </summary>
public interface IRelationService
{
    /// <summary>Says <paramref name="id"/> waits for <paramref name="dependsOn"/>. A cycle is refused.</summary>
    PlanSummary AddDependency(string id, string dependsOn, string actor = "user");

    PlanSummary RemoveDependency(string id, string dependsOn, string actor = "user");

    PlanSummary SetPriority(string id, string priority, string actor = "user");

    /// <summary>Adds and removes tags; the others stay.</summary>
    PlanSummary ChangeTags(
        string id, IReadOnlyCollection<string>? add = null, IReadOnlyCollection<string>? remove = null, string actor = "user");

    /// <summary>Puts a plan in a group, creating it by name; null or empty takes it out.</summary>
    PlanSummary SetGroup(string id, string? group, string actor = "user");

    /// <summary>Groups that have at least one visible plan.</summary>
    IReadOnlyList<PlanGroup> ListGroups();

    /// <summary>
    /// The dependencies of a group, a repository or everything, with the plans outside the selection
    /// that its plans wait for or that wait for them.
    /// </summary>
    DependencyGraph Graph(string? group = null, long? repoId = null);
}
