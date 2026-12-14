using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Per-agent figures from the history, claims and notes. Read-only.</summary>
public interface IAgentScorecard
{
    /// <summary>
    /// One row per agent name that closed, claimed or handed off a plan in today and the previous
    /// <paramref name="days"/> - 1 days, in local time. The user and the file scanner are not agents.
    /// </summary>
    IReadOnlyList<AgentScore> Scorecard(int days);
}
