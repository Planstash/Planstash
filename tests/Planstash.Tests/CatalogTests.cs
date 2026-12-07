using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class CatalogTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-test-").FullName;
    private readonly string _root;
    private readonly string _repo;
    private readonly TestCatalog _catalog;

    public CatalogTests()
    {
        _root = Path.Combine(_temp, "kod klasörü");
        _repo = Path.Combine(_root, "app");
        Directory.CreateDirectory(_repo);
        Git(_repo, "init", "-q");
        _catalog = new TestCatalog(Path.Combine(_temp, "db", "planstash.db"));
    }

    public void Dispose()
    {
        _catalog.Dispose();
        // Git writes its objects read-only, which Windows refuses to delete.
        foreach (var file in Directory.EnumerateFiles(_temp, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_temp, recursive: true);
    }

    private static string Git(string directory, params string[] args)
    {
        var start = new ProcessStartInfo("git", args) { WorkingDirectory = directory, RedirectStandardOutput = true };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        return output;
    }

    private string Put(string relative, string content, string? repo = null)
    {
        var path = Path.Combine(repo ?? _repo, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return path;
    }

    private PlanSummary Only() => Assert.Single(_catalog.Plans.ListPlans(includeMissing: true).Plans);

    [Fact]
    public void FindsTrackedUntrackedAndIgnoredPlansWithoutTouchingTheRepository()
    {
        Put(".gitignore", ".local-planning/\n");
        Put("PLAN.md", "# Tracked");
        Git(_repo, "add", ".gitignore", "PLAN.md");
        Put("docs/gelistirme-plani.md", "# Untracked");
        Put(".local-planning/queue.md", "# Ignored");
        Put("README.md", "# Not a plan");
        Put("docs/explanation.md", "# Not a plan either");
        Put("node_modules/x/PLAN.md", "# Dependency");
        var before = Git(_repo, "status", "--porcelain", "--ignored");

        var report = _catalog.Scans.Scan(_root);

        Assert.True(report.Completed);
        Assert.Equal(["Ignored", "Tracked", "Untracked"], _catalog.Plans.ListPlans().Plans.Select(p => p.Title).Order());
        Assert.Equal(before, Git(_repo, "status", "--porcelain", "--ignored"));
        Assert.Equal(0, _catalog.Scans.Scan(_root).Added);
    }

    [Fact]
    public void LocalStatusHoldsUntilTheFileStatesSomethingNew()
    {
        Put("PLAN.md", "---\ntitle: Review\nstatus: open\n---\nbody");
        _catalog.Scans.Scan(_root);
        var plan = Only();

        var closed = _catalog.Plans.SetStatus(plan.Id, PlanStatus.Closed, plan.Revision);
        Put("PLAN.md", "---\ntitle: Review\nstatus: open\n---\nedited body");
        _catalog.Scans.Scan(_root);
        Assert.Equal(PlanStatus.Closed, Only().Status);
        Assert.Equal(closed.Revision, Only().Revision);

        Put("PLAN.md", "---\ntitle: Review\nstatus: wip\n---\nedited body");
        _catalog.Scans.Scan(_root);
        Assert.Equal(PlanStatus.InProgress, Only().Status);
        Assert.Equal("file", _catalog.Plans.GetPlan(plan.Id).History[0].Actor);
    }

    [Fact]
    public void RemovingAFolderDropsItsFilePlansButKeepsSavedOnesAndTheFiles()
    {
        var file = Put("PLAN.md", "# From a file");
        _catalog.Scans.Scan(_root);
        var scanned = Only();
        _catalog.Plans.SetStatus(scanned.Id, PlanStatus.Closed, scanned.Revision);
        _catalog.Accesses.RecordAccess(scanned.Id, "mcp:codex");
        var saved = _catalog.Plans.SavePlan("Saved", "body", scanned.RepoId);
        var sequence = _catalog.Repositories.ChangeSequence();

        _catalog.Repositories.RemoveRoot(Assert.Single(_catalog.Repositories.Roots()));

        var left = Assert.Single(_catalog.Plans.AllPlans());
        Assert.Equal(saved.Id, left.Id);
        Assert.Null(left.RepoId);
        Assert.Empty(_catalog.Repositories.Roots());
        Assert.True(File.Exists(file));
        Assert.True(_catalog.Repositories.ChangeSequence() > sequence);
        Assert.Equal("not_found", Assert.Throws<PlanstashException>(() => _catalog.Plans.GetPlan(scanned.Id)).Code);

        // Hidden, not deleted: adding the folder again restores the same record and the saved plan's link.
        _catalog.Scans.Scan(_root);
        Assert.NotEmpty(_catalog.Plans.GetPlan(scanned.Id).History);
        Assert.Equal(scanned.RepoId, _catalog.Plans.GetPlan(saved.Id).Plan.RepoId);
    }

    [Fact]
    public void ARemovedFoldersRepositoryCanBeFoundThroughAnotherFolder()
    {
        Put("PLAN.md", "# Shared");
        _catalog.Scans.Scan(_root);
        var id = Only().Id;
        _catalog.Repositories.RemoveRoot(_root);

        _catalog.Scans.Scan(_repo);

        Assert.Equal(id, Only().Id);
    }

    [Fact]
    public void CountsChecklistProgressOutsideCodeBlocks()
    {
        Put("PLAN.md", "# Steps\n- [x] one\n- [ ] two\n  1. [X] nested\n```\n- [ ] sample\n```\n[ ] not a list item");
        _catalog.Scans.Scan(_root);
        Assert.Equal((2, 3), (Only().TasksDone, Only().TasksTotal));

        var saved = _catalog.Plans.SavePlan("Saved", "- [ ] a\n- [x] b");
        Assert.Equal((1, 2), (saved.TasksDone, saved.TasksTotal));
    }

    [Fact]
    public void SearchLooksInsideFilesAndSavedPlans()
    {
        var file = Put("PLAN.md", "# Title\nThe retry budget is here.");
        _catalog.Scans.Scan(_root);
        var saved = _catalog.Plans.SavePlan("Saved", "Another RETRY note");

        Assert.Equal(2, _catalog.Plans.ListPlans(query: "retry").Total);
        Assert.Equal([saved.Id], _catalog.Plans.SearchContent("another"));
        Assert.Empty(_catalog.Plans.SearchContent("r"));

        File.WriteAllText(file, "# Title\nChanged text, longer than before.");
        _catalog.Scans.Scan(_root);
        Assert.Single(_catalog.Plans.ListPlans(query: "retry").Plans);
    }

    [Fact]
    public void BrokenFrontMatterStaysVisibleAsUnknown()
    {
        Put("PLAN.md", "---\nstatus: done\n# Heading wins");
        _catalog.Scans.Scan(_root);

        Assert.Equal("Heading wins", Only().Title);
        Assert.Equal(PlanStatus.Unknown, Only().Status);
    }

    [Fact]
    public void MoveKeepsTheIdAndDeleteKeepsTheHistory()
    {
        var path = Put("PLAN.md", "# Movable");
        _catalog.Scans.Scan(_root);
        var id = Only().Id;

        Directory.CreateDirectory(Path.Combine(_repo, "plans"));
        File.Move(path, Path.Combine(_repo, "plans", "moved.md"));
        Assert.Equal(1, _catalog.Scans.Scan(_root).Moved);
        Assert.Equal((id, "plans/moved.md"), (Only().Id, Only().Path));

        File.Delete(Path.Combine(_repo, "plans", "moved.md"));
        _catalog.Scans.Scan(_root);
        Assert.Equal(Availability.Missing, Only().Availability);
        Assert.Empty(_catalog.Plans.ListPlans().Plans);
        Assert.NotEmpty(_catalog.Plans.GetPlan(id).History);
    }

    [Fact]
    public void ALostPlanCanBeLinkedToItsRewrittenFileAndKeepsItsHistory()
    {
        var path = Put("PLAN.md", "# Before the move");
        _catalog.Scans.Scan(_root);
        var lost = _catalog.Plans.SetStatus(Only().Id, PlanStatus.InProgress, Only().Revision);
        File.Delete(path);
        Put("plans/after.md", "# After the move, edited too much to be recognised");
        _catalog.Scans.Scan(_root);
        var found = _catalog.Plans.AllPlans().Single(p => p.Availability == Availability.Ok);
        Assert.Equal([found.Id], _catalog.Plans.RelinkCandidates(lost.Id).Select(p => p.Id));

        var linked = _catalog.Plans.Relink(lost.Id, found.Id);

        Assert.Equal((lost.Id, "plans/after.md", PlanStatus.InProgress, Availability.Ok),
            (linked.Id, linked.Path, linked.Status, linked.Availability));
        Assert.Equal(lost.Id, Only().Id);
        _catalog.Scans.Scan(_root);
        Assert.Equal(lost.Id, Only().Id);
    }

    [Fact]
    public void AFileSomeoneAlreadyWorkedWithIsNotARelinkTarget()
    {
        var path = Put("PLAN.md", "# Lost");
        Put("plans/other.md", "# Other");
        _catalog.Scans.Scan(_root);
        var lost = _catalog.Plans.AllPlans().Single(p => p.Title == "Lost");
        var other = _catalog.Plans.AllPlans().Single(p => p.Title == "Other");
        _catalog.Claims.AddNote(other.Id, "mine");
        File.Delete(path);
        _catalog.Scans.Scan(_root);

        Assert.Empty(_catalog.Plans.RelinkCandidates(lost.Id));
        Assert.Equal("invalid_input", Assert.Throws<PlanstashException>(() => _catalog.Plans.Relink(lost.Id, other.Id)).Code);
    }

    [Fact]
    public void AnUnreachableRootDoesNotLookLikeDeletion()
    {
        Put("PLAN.md", "# Offline");
        _catalog.Scans.Scan(_root);

        Directory.Move(_root, _root + "-away");
        Assert.False(_catalog.Scans.Scan(_root).Completed);
        Assert.Equal(Availability.Unavailable, Only().Availability);

        Directory.Move(_root + "-away", _root);
        _catalog.Scans.Scan(_root);
        Assert.Equal(Availability.Ok, Only().Availability);
    }

    [Fact]
    public void AFolderWithoutGitIsItsOwnSource()
    {
        var folder = Path.Combine(_temp, "notes");
        Put("PLAN.md", "# Loose", folder);

        _catalog.Scans.Scan(folder);

        Assert.Equal("notes", Only().Repo);
    }

    [Fact]
    public void LinkedFilesAreNotFollowed()
    {
        var outside = Put("secret.md", "# Outside", Path.Combine(_temp, "outside"));
        File.CreateSymbolicLink(Path.Combine(_repo, "PLAN.md"), outside);

        _catalog.Scans.Scan(_root);

        Assert.Empty(_catalog.Plans.ListPlans().Plans);
    }

    [Fact]
    public void SaveIsIdempotentAndStaleWritesConflict()
    {
        var first = _catalog.Plans.SavePlan("Research", "# body", requestId: "r1");
        Assert.Equal(first.Id, _catalog.Plans.SavePlan("Research", "# body", requestId: "r1").Id);
        Assert.Equal("conflict", Assert.Throws<PlanstashException>(() => _catalog.Plans.SavePlan("Research", "other", requestId: "r1")).Code);

        var closed = _catalog.Plans.SetStatus(first.Id, PlanStatus.Closed, first.Revision);
        // Same target is a no-op even with an old revision; a different one conflicts.
        Assert.Equal(closed.Revision, _catalog.Plans.SetStatus(first.Id, PlanStatus.Closed, first.Revision).Revision);
        var conflict = Assert.Throws<PlanstashException>(() => _catalog.Plans.SetStatus(first.Id, PlanStatus.Open, first.Revision));
        Assert.Equal(("conflict", closed.Revision), (conflict.Code, conflict.CurrentRevision));
        Assert.Equal(2, _catalog.Plans.GetPlan(first.Id).History.Count);
    }

    [Fact]
    public void ListsInPages()
    {
        for (var i = 0; i < 3; i++) _catalog.Plans.SavePlan($"Plan {i}", "x");

        var first = _catalog.Plans.ListPlans(limit: 2);
        var second = _catalog.Plans.ListPlans(limit: 2, cursor: first.NextCursor);

        Assert.Equal((3, 2, 1), (first.Total, first.Plans.Count, second.Plans.Count));
        Assert.Null(second.NextCursor);
    }

    [Fact]
    public void ABackgroundScanDoesNotBringARemovedFolderBack()
    {
        Put("PLAN.md", "# Gone");
        _catalog.Scans.Scan(_root);
        _catalog.Repositories.RemoveRoot(_root);

        Assert.True(_catalog.Scans.Rescan(_root).Completed);

        Assert.Empty(_catalog.Repositories.Roots());
        Assert.Empty(_catalog.Plans.ListPlans().Plans);
    }

    [Fact]
    public void ARefreshThatOutlastsItsBudgetStillFinishes()
    {
        _catalog.Scans.Scan(_root);
        Put("PLAN.md", "# Late");

        Assert.True(_catalog.Scans.Refresh(TimeSpan.Zero, TimeSpan.Zero));

        Assert.True(SpinWait.SpinUntil(() => _catalog.Plans.ListPlans().Total == 1 && _catalog.Scans.Rescan(_root).Completed, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void WhatCannotBeReadIsUnavailableNotMissing()
    {
        var hidden = Put("plans/hidden.md", "---\nstatus: open\n---\n# Hidden");
        var large = Put("PLAN.md", "# Large");
        _catalog.Scans.Scan(_root);
        File.WriteAllText(large, new string('x', 3 * 1024 * 1024));
        var folder = Path.GetDirectoryName(hidden)!;
        // Windows has no file mode to take the folder away with.
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(folder, UnixFileMode.None);
        try
        {
            _catalog.Scans.Scan(_root);
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var plans = _catalog.Plans.ListPlans(includeMissing: true).Plans;
        Assert.Equal(Availability.Unavailable, plans.Single(p => p.Title == "Large").Availability);
        if (!OperatingSystem.IsWindows())
            Assert.Equal((Availability.Unavailable, PlanStatus.Open),
                (plans.Single(p => p.Title == "Hidden").Availability, plans.Single(p => p.Title == "Hidden").Status));
    }

    [Fact]
    public void ARecordPointingOutsideItsRepositoryIsNotRead()
    {
        Put("PLAN.md", "# Inside");
        _catalog.Scans.Scan(_root);
        var id = Only().Id;
        File.WriteAllText(Path.Combine(_root, "secret.md"), "secret");
        using (var connection = new SqliteConnection($"Data Source={Path.Combine(_temp, "db", "planstash.db")};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE plans SET rel_path = '../secret.md'";
            Assert.Equal(1, command.ExecuteNonQuery());
        }

        Assert.Null(_catalog.Plans.GetPlan(id).Markdown);
        Assert.Null(_catalog.Plans.SourceFile(id));
        Assert.Empty(_catalog.Plans.SearchContent("secret", CultureInfo.InvariantCulture.CompareInfo));
    }

    [Fact]
    public void ALocalStatusCanBeGivenUpForTheFilesStatus()
    {
        Put("PLAN.md", "---\nstatus: open\n---\n# Review");
        _catalog.Scans.Scan(_root);
        var plan = Only();
        Assert.Equal(plan.Revision, _catalog.Plans.UseSourceStatus(plan.Id).Revision);
        var closed = _catalog.Plans.SetStatus(plan.Id, PlanStatus.Closed, plan.Revision);

        var restored = _catalog.Plans.UseSourceStatus(plan.Id);

        Assert.Equal((PlanStatus.Open, closed.Revision + 1), (restored.Status, restored.Revision));
        var saved = _catalog.Plans.SavePlan("In the app", "x");
        Assert.Equal("invalid_input", Assert.Throws<PlanstashException>(() => _catalog.Plans.UseSourceStatus(saved.Id)).Code);
    }
}
