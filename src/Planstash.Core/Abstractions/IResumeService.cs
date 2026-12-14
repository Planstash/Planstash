using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Gathers what an agent needs to pick a plan up again, with caps on every part.</summary>
public interface IResumeService
{
    /// <summary>
    /// Builds the pack for a plan read with <see cref="PlanDetail"/>. <paramref name="changes"/> is what the reading
    /// agent saw change, measured before its read was recorded. Git is only read, in the tracked repository.
    /// </summary>
    ResumePack Build(PlanDetail detail, PlanChanges? changes);
}
