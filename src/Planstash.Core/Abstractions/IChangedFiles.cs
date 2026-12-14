using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

public interface IChangedFiles
{
    /// <summary>
    /// The files a claimed plan's work changed since the claim: the net change of its commits, and uncommitted edits
    /// when its worktree is known. Paths are relative to the repository root, sorted. Git is only read. Null when there
    /// is no claim or repository, or Git cannot tell.
    /// </summary>
    IReadOnlyList<string>? ChangedSinceClaim(PlanSummary plan);
}
