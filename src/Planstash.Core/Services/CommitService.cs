using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Files;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

// The branch and worktree of a claim are whatever an agent reported. They are only compared with what Git
// lists for the tracked repository: never passed to Git, and Git never runs in the reported folder.
internal sealed class CommitService(CatalogDatabase database, IProcessRunner processes) : ICommitService
{
    public ClaimCommit? LastCommit(PlanSummary plan)
    {
        if (plan.Claim is not { } claim || plan.RepoId is not { } repo) return null;

        string? root;
        using (var db = database.Open()) root = db.Repos.Where(r => r.Id == repo).Select(r => r.Path).FirstOrDefault();
        // Without its own .git, Git would answer for whatever repository surrounds the folder.
        if (root is null || !Path.Exists(Path.Combine(root, ".git"))) return null;

        try
        {
            var at = OnBranch(root, claim.Branch) ?? InWorktree(root, claim.Worktree);
            return at is { } committed
                ? new(committed, ClaimStore.IsQuiet(committed, claim.ClaimedAt, DateTimeOffset.UtcNow))
                : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private DateTimeOffset? OnBranch(string root, string? branch)
    {
        if (string.IsNullOrWhiteSpace(branch)) return null;
        var name = branch.StartsWith("refs/heads/", StringComparison.Ordinal) ? branch : $"refs/heads/{branch}";
        return Git(root, "for-each-ref", "--format=%(refname)%09%(committerdate:iso-strict)", "refs/heads")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r').Split('\t'))
            .Where(parts => parts.Length == 2 && parts[0] == name)
            .Select(parts => Time(parts[1]))
            .FirstOrDefault();
    }

    private DateTimeOffset? InWorktree(string root, string? worktree)
    {
        if (string.IsNullOrWhiteSpace(worktree)) return null;
        var found = false;
        foreach (var field in Git(root, "worktree", "list", "--porcelain", "-z").Split('\0'))
        {
            if (field.StartsWith("worktree ", StringComparison.Ordinal))
                found = WorkingDirectory.IsSame(worktree, field["worktree ".Length..]);
            else if (found && field.StartsWith("HEAD ", StringComparison.Ordinal))
                return Time(Git(root, "log", "-1", "--no-show-signature", "--format=%cI", field["HEAD ".Length..], "--").Trim());
        }
        return null;
    }

    private static DateTimeOffset? Time(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

    private string Git(string root, params string[] arguments) =>
        processes.Run("git", ["--no-pager", "--no-optional-locks", "-C", root, .. arguments]);
}
