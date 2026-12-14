using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Files;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

// Like CommitService: the claim's branch and worktree are reported by an agent, so they are only matched with what Git
// lists for the tracked repository. Git then runs in the path Git itself listed, never in the reported text.
internal sealed class ChangedFiles(CatalogDatabase database, IProcessRunner processes) : IChangedFiles
{
    public IReadOnlyList<string>? ChangedSinceClaim(PlanSummary plan)
    {
        if (plan.Claim is not { } claim || plan.RepoId is not { } repo) return null;

        string? root;
        using (var db = database.Open()) root = db.Repos.Where(r => r.Id == repo).Select(r => r.Path).FirstOrDefault();
        if (root is null || !Path.Exists(Path.Combine(root, ".git"))) return null;
        if (!DateTimeOffset.TryParse(claim.ClaimedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var since))
            return null;

        try
        {
            // Uncommitted edits exist only in a worktree, so it is preferred to the branch.
            string? at = null, tip = null;
            var uncommitted = false;
            if (Worktree(root, claim.Worktree) is { } listed) (at, tip, uncommitted) = (listed, "HEAD", true);
            else if (Branch(root, claim.Branch) is { } branch) (at, tip) = (root, branch);
            if (at is null || tip is null) return null;

            var stamp = since.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            var files = new SortedSet<string>(StringComparer.Ordinal);
            // The newest commit from before the claim is the baseline: what the claim changed is the net change from there to the tip.
            var baseline = Git(at, "rev-list", "-1", "--before=" + stamp, tip).Trim();
            var committed = baseline.Length > 0
                ? Names(Git(at, "diff", "--name-only", "--no-renames", "-z", baseline, tip))
                : Names(Git(at, "log", "--format=", "--name-only", "--no-renames", "-z", "--since=" + stamp, tip));
            files.UnionWith(committed);
            if (uncommitted)
            {
                // Porcelain v1 lines are "XY path"; with --no-renames each path has its own entry.
                foreach (var entry in Names(Git(at, "status", "--porcelain=v1", "-z", "--no-renames", "--untracked-files=all")))
                    if (entry.Length > 3) files.Add(entry[3..]);
            }
            return files.ToList();
        }
        catch (IOException)
        {
            return null;
        }
    }

    // The path as Git lists it, for a folder that is one of the repository's worktrees; otherwise null.
    private string? Worktree(string root, string? worktree)
    {
        if (string.IsNullOrWhiteSpace(worktree)) return null;
        foreach (var field in Git(root, "worktree", "list", "--porcelain", "-z").Split('\0'))
        {
            if (!field.StartsWith("worktree ", StringComparison.Ordinal)) continue;
            var listed = field["worktree ".Length..];
            if (WorkingDirectory.IsSame(worktree, listed)) return listed;
        }
        return null;
    }

    // The full ref name of a local branch, as Git lists it; otherwise null.
    private string? Branch(string root, string? branch)
    {
        if (string.IsNullOrWhiteSpace(branch)) return null;
        var name = branch.StartsWith("refs/heads/", StringComparison.Ordinal) ? branch : $"refs/heads/{branch}";
        return Git(root, "for-each-ref", "--format=%(refname)", "refs/heads")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .FirstOrDefault(refname => refname == name);
    }

    private static string[] Names(string output) => output.Split('\0', StringSplitOptions.RemoveEmptyEntries);

    private string Git(string directory, params string[] arguments) =>
        processes.Run("git", ["--no-pager", "--no-optional-locks", "-C", directory, .. arguments]);
}
