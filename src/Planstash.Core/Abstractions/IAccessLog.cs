using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Which agent read which plan, and when.</summary>
public interface IAccessLog
{
    /// <summary>Notes that an agent read a plan. A busy catalog must not fail the read itself.</summary>
    void RecordAccess(string id, string actor);

    IReadOnlyList<PlanAccess> ListAccesses(string id);

    /// <summary>Forgets reads older than <paramref name="age"/>. Status history and notes are kept.</summary>
    void Prune(TimeSpan age);
}
