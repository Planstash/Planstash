using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Files;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

// The branch and worktree of a claim are whatever an agent reported. They are only compared with what Git lists for the
// tracked repository: never passed to Git. Git runs in a worktree folder only when Git itself listed that folder.
internal sealed class CommitService(CatalogDatabase database, IProcessRunner processes) : ICommitService
{
    private const int CommitLimit = 10;
    private const int CommitWindow = 50;
    private const int FileLimit = 50;
    private const int SubjectLength = 120;

    public ClaimCommit? LastCommit(PlanSummary plan)
    {
        if (plan.Claim is not { } claim || TrackedRoot(plan) is not { } root) return null;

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

    public ClaimGit? Work(PlanSummary plan, string? branch, string? worktree, DateTimeOffset? since)
    {
        if (TrackedRoot(plan) is not { } root) return null;

        try
        {
            var (commit, folder) = Locate(root, branch, worktree);
            if (commit is null && folder is null) return null;
            IReadOnlyList<GitCommit> commits = [];
            IReadOnlyList<ChangedFile> files = [];
            var (commitsCut, filesCut) = (false, false);
            if (commit is not null) (commits, commitsCut) = Log(root, commit, since);
            if (folder is not null) (files, filesCut) = Changes(folder);
            return new(commits, commitsCut, files, filesCut);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private string? TrackedRoot(PlanSummary plan)
    {
        if (plan.RepoId is not { } repo) return null;

        string? root;
        using (var db = database.Open()) root = db.Repos.Where(r => r.Id == repo).Select(r => r.Path).FirstOrDefault();
        // Without its own .git, Git would answer for whatever repository surrounds the folder.
        return root is null || !Path.Exists(Path.Combine(root, ".git")) ? null : root;
    }

    private DateTimeOffset? OnBranch(string root, string? branch)
    {
        if (string.IsNullOrWhiteSpace(branch)) return null;
        var name = BranchName(branch);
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

    // The commit a claim points at, and the folder of its worktree as Git lists it. Both are null when neither is found.
    private (string? Commit, string? Folder) Locate(string root, string? branch, string? worktree)
    {
        string? folder = null;
        string? head = null;
        if (!string.IsNullOrWhiteSpace(worktree))
        {
            var found = false;
            foreach (var field in Git(root, "worktree", "list", "--porcelain", "-z").Split('\0'))
            {
                if (field.StartsWith("worktree ", StringComparison.Ordinal))
                {
                    found = WorkingDirectory.IsSame(worktree, field["worktree ".Length..]);
                    if (found) folder = field["worktree ".Length..];
                }
                else if (found && field.StartsWith("HEAD ", StringComparison.Ordinal))
                {
                    head = field["HEAD ".Length..];
                    break;
                }
            }
        }

        return (BranchCommit(root, branch) ?? head, folder);
    }

    private string? BranchCommit(string root, string? branch)
    {
        if (string.IsNullOrWhiteSpace(branch)) return null;
        var name = BranchName(branch);
        return Git(root, "for-each-ref", "--format=%(refname)%09%(objectname)", "refs/heads")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r').Split('\t'))
            .Where(parts => parts.Length == 2 && parts[0] == name)
            .Select(parts => parts[1])
            .FirstOrDefault();
    }

    // Newest first. Only the first commits of a window are read; a longer history counts as cut short.
    private (IReadOnlyList<GitCommit> Commits, bool Cut) Log(string root, string commit, DateTimeOffset? since)
    {
        var lines = Git(root, "log", "-n", CommitWindow.ToString(CultureInfo.InvariantCulture), "--no-show-signature",
                "--format=%h%x1f%cI%x1f%s", commit, "--")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var commits = new List<GitCommit>();
        foreach (var line in lines)
        {
            var parts = line.TrimEnd('\r').Split('\u001f', 3);
            if (parts.Length == 3 && Time(parts[1]) is { } at && (since is not { } from || at >= from))
                commits.Add(new(parts[0], at, Shorten(parts[2], SubjectLength)));
        }
        return (commits.Take(CommitLimit).ToList(), commits.Count > CommitLimit || lines.Length == CommitWindow);
    }

    // Porcelain status with NUL separators: "XY path", and a rename or copy is followed by its old path.
    private (IReadOnlyList<ChangedFile> Files, bool Cut) Changes(string folder)
    {
        var fields = Git(folder, "status", "--porcelain=v1", "-z").Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var files = new List<ChangedFile>();
        for (var i = 0; i < fields.Length; i++)
        {
            var field = fields[i];
            if (field.Length < 4) continue;
            var code = field[..2];
            if (code.Contains('R') || code.Contains('C')) i++;
            files.Add(new(code.Trim(), field[3..]));
        }
        return (files.Take(FileLimit).ToList(), files.Count > FileLimit);
    }

    private static string BranchName(string branch) =>
        branch.StartsWith("refs/heads/", StringComparison.Ordinal) ? branch : $"refs/heads/{branch}";

    private static string Shorten(string text, int length) => text.Length <= length ? text : text[..length] + "…";

    private static DateTimeOffset? Time(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

    private string Git(string root, params string[] arguments) =>
        processes.Run("git", ["--no-pager", "--no-optional-locks", "-C", root, .. arguments]);
}
