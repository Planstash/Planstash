using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>
/// Dependencies, priority and groups. Kept in the catalog only; being blocked is a warning, not a lock.
/// </summary>
public interface IRelationService
{
    /// <summary>Says <paramref name="id"/> waits for <paramref name="dependsOn"/>. A cycle is refused.</summary>
    PlanSummary AddDependency(string id, string dependsOn, string actor = "user");

    PlanSummary RemoveDependency(string id, string dependsOn, string actor = "user");

    PlanSummary SetPriority(string id, string priority, string actor = "user");

    /// <summary>Puts a plan in a group, creating it by name; null or empty takes it out.</summary>
    PlanSummary SetGroup(string id, string? group, string actor = "user");

    /// <summary>Groups that have at least one visible plan.</summary>
    IReadOnlyList<PlanGroup> ListGroups();
}
