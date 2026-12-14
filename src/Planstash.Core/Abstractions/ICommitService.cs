using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

public interface ICommitService
{
    /// <summary>
    /// The newest commit on the claim's branch or, failing that, in its worktree. Git is only read, and only in the
    /// plan's tracked repository. Null when there is no claim or repository, or neither is known to Git.
    /// </summary>
    ClaimCommit? LastCommit(PlanSummary plan);

    /// <summary>
    /// The newest commits of a branch (or of the worktree's HEAD when the branch is unknown), and the files changed
    /// in that worktree. With <paramref name="since"/>, only commits made at or after it. Null when Git cannot find
    /// the branch or worktree in the tracked repository. The reported names are matched with what Git lists, never
    /// passed to Git.
    /// </summary>
    ClaimGit? Work(PlanSummary plan, string? branch, string? worktree, DateTimeOffset? since);
}
