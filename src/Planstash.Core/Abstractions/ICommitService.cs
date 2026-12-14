using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

public interface ICommitService
{
    /// <summary>
    /// The newest commit on the claim's branch or, failing that, in its worktree. Git is only read, and only in the
    /// plan's tracked repository. Null when there is no claim or repository, or neither is known to Git.
    /// </summary>
    ClaimCommit? LastCommit(PlanSummary plan);
}
