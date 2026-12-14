using Microsoft.Data.Sqlite;
using Planstash.Core.Documents;
using Planstash.Core.Models;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class VersionTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-versions-").FullName;
    private readonly string _database;
    private readonly TestCatalog _catalog;

    public VersionTests()
    {
        _database = Path.Combine(_temp, "planstash.db");
        _catalog = new TestCatalog(_database);
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private long Execute(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={_database};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() is long value ? value : 0;
    }

    private static List<string> Changed(PlanChanges? changes) => changes?.Lines
        .Where(l => l.Kind is DiffKind.Added or DiffKind.Removed)
        .Select(l => (l.Kind == DiffKind.Added ? "+" : "-") + l.Text)
        .ToList() ?? [];

    private void Update(string id, string text) =>
        _catalog.Plans.UpdatePlan(id, text, _catalog.Plans.GetPlan(id).Plan.Revision);

    private (string Root, string File) Folder(string text)
    {
        var root = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "PLAN.md");
        File.WriteAllText(file, text);
        return (root, file);
    }

    [Fact]
    public void WithoutAnAgentReadTheChangeIsFromThePreviousVersion()
    {
        var plan = _catalog.Plans.SavePlan("a", "one\ntwo");
        Assert.Null(_catalog.Plans.ChangesSinceRead(plan.Id));

        Update(plan.Id, "one\nthree");

        var changes = _catalog.Plans.ChangesSinceRead(plan.Id);
        Assert.Equal(ChangeBase.PreviousVersion, changes!.Since);
        Assert.Equal(["-two", "+three"], Changed(changes));
    }

    [Fact]
    public void TheChangeSpansEverythingSinceTheLastAgentRead()
    {
        var plan = _catalog.Plans.SavePlan("a", "one");
        _catalog.Accesses.RecordAccess(plan.Id, "mcp:codex");
        Assert.Null(_catalog.Plans.ChangesSinceRead(plan.Id));

        Update(plan.Id, "one\ntwo");
        Update(plan.Id, "one\ntwo\nthree");

        var changes = _catalog.Plans.ChangesSinceRead(plan.Id);
        Assert.Equal(ChangeBase.AgentRead, changes!.Since);
        Assert.Equal(["+two", "+three"], Changed(changes));

        _catalog.Accesses.RecordAccess(plan.Id, "mcp:codex");
        Assert.Null(_catalog.Plans.ChangesSinceRead(plan.Id));
    }

    [Fact]
    public void OnlyTheNewestVersionsAreKept()
    {
        var plan = _catalog.Plans.SavePlan("a", "0");
        _catalog.Accesses.RecordAccess(plan.Id, "mcp:codex");
        for (var i = 1; i <= 15; i++) Update(plan.Id, $"{i}");

        Assert.Equal(10, Execute("SELECT count(*) FROM plan_versions"));
        var changes = _catalog.Plans.ChangesSinceRead(plan.Id);
        Assert.Equal(ChangeBase.OldestKept, changes!.Since);
        Assert.Equal(["-6", "+15"], Changed(changes));
    }

    [Fact]
    public void AScannedFileShowsWhatChangedSinceTheLastScan()
    {
        var (root, file) = Folder("# Plan\nold");
        _catalog.Scans.Scan(root);
        var id = Assert.Single(_catalog.Plans.AllPlans()).Id;

        File.WriteAllText(file, "# Plan\nnew step");
        _catalog.Scans.Scan(root);

        Assert.Equal(["-old", "+new step"], Changed(_catalog.Plans.ChangesSinceRead(id)));
        Assert.Equal(2, Execute("SELECT count(*) FROM plan_versions"));
    }

    [Fact]
    public void AnUnchangedFileWithoutAVersionIsReadOnceMore()
    {
        var (root, _) = Folder("# Plan");
        _catalog.Scans.Scan(root);
        Execute("DELETE FROM plan_versions");

        var report = _catalog.Scans.Scan(root);
        _catalog.Scans.Scan(root);

        Assert.Equal(0, report.Updated);
        Assert.Equal(1, Execute("SELECT count(*) FROM plan_versions"));
    }

    [Fact]
    public void ARelinkedPlanKeepsTheTextOfBothRecords()
    {
        var (root, file) = Folder("# Plan\nold");
        _catalog.Scans.Scan(root);
        var lost = Assert.Single(_catalog.Plans.AllPlans()).Id;
        File.Delete(file);
        File.WriteAllText(Path.Combine(root, "PLAN-v2.md"), "# Plan\nnew");
        _catalog.Scans.Scan(root);
        var found = Assert.Single(_catalog.Plans.RelinkCandidates(lost)).Id;

        _catalog.Plans.Relink(lost, found);

        Assert.Equal(["-old", "+new"], Changed(_catalog.Plans.ChangesSinceRead(lost)));
    }

    [Fact]
    public void ADiffKeepsAFewLinesAroundEachChange()
    {
        var before = string.Join('\n', Enumerable.Range(1, 30));
        var after = before.Replace("\n15\n", "\nfifteen\n") + "\n31";

        var lines = LineDiff.Compare(before, after.Replace("\n", "\r\n"));

        Assert.Equal(
            ["⋯", "12", "13", "14", "15", "fifteen", "16", "17", "18", "⋯", "28", "29", "30", "31"],
            lines.Select(l => l.Text));
        Assert.Equal(DiffKind.Removed, lines[4].Kind);
        Assert.Equal(DiffKind.Added, lines[5].Kind);
        Assert.Empty(LineDiff.Compare("a\nb\n", "a\r\nb"));
    }

    [Theory]
    [InlineData("a b c a b b a", "c b a b a c")]
    [InlineData("", "a b")]
    [InlineData("a b", "")]
    [InlineData("x a b c", "a b c y")]
    public void ADiffTurnsOneTextIntoTheOther(string first, string second)
    {
        var (before, after) = (first.Replace(' ', '\n'), second.Replace(' ', '\n'));

        var lines = LineDiff.Compare(before, after);

        Assert.Equal(before, string.Join('\n', lines.Where(l => l.Kind != DiffKind.Added).Select(l => l.Text)));
        Assert.Equal(after, string.Join('\n', lines.Where(l => l.Kind != DiffKind.Removed).Select(l => l.Text)));
    }

    [Fact]
    public void TextsThatShareAlmostNothingAreShownAsReplaced()
    {
        var before = string.Join('\n', Enumerable.Range(0, 3000).Select(i => $"old {i}"));
        var after = string.Join('\n', Enumerable.Range(0, 3000).Select(i => $"new {i}"));

        var lines = LineDiff.Compare(before, after);

        Assert.Equal(3000, lines.Count(l => l.Kind == DiffKind.Removed));
        Assert.Equal(3000, lines.Count(l => l.Kind == DiffKind.Added));
    }

    [Fact]
    public void TheDetailOffersTheChangesAndDropsThemOnceAnAgentReads()
    {
        var plan = _catalog.Plans.SavePlan("a", "one");
        Update(plan.Id, "two");
        var model = new MainViewModel(
            _catalog.Plans, _catalog.Repositories, _catalog.Accesses, _catalog.Scans, _catalog.Claims, _catalog.Relations, _catalog.Commits, _catalog.Questions);

        model.Selected = Assert.Single(model.Rows);
        model.ShowChanges = true;

        Assert.True(model.IsDiffShown);
        Assert.Equal(["−", "+"], model.Changes.Select(c => c.Marker));

        _catalog.Accesses.RecordAccess(plan.Id, "mcp:codex");
        model.ReloadIfChanged();

        Assert.False(model.IsDiffShown);
        Assert.Empty(model.Changes);
    }
}
