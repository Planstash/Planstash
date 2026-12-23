using Planstash.Core.Models;
using Planstash.Desktop.Resources;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class MainViewModelTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-main-").FullName;
    private readonly TestCatalog _catalog;

    public MainViewModelTests() => _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private MainViewModel Model() => new(
        _catalog.Plans, _catalog.Repositories, _catalog.Accesses, _catalog.Scans, _catalog.Claims, _catalog.Relations, _catalog.Commits, _catalog.Questions,
        verify: _catalog.Verify);

    [Fact]
    public void AStatusConflictKeepsTheTypedNote()
    {
        var plan = _catalog.Plans.SavePlan("Shared", "x");
        var model = Model();
        model.Selected = Assert.Single(model.Rows);
        model.Note = "half typed";
        _catalog.Plans.SetStatus(plan.Id, PlanStatus.InProgress, plan.Revision, actor: "mcp:codex");

        model.ApplyStatusCommand.Execute(PlanStatus.Closed);

        Assert.Equal("half typed", model.Note);
        Assert.Equal(PlanStatus.InProgress, _catalog.Plans.GetPlan(plan.Id).Plan.Status);
    }

    [Fact]
    public void MarkingSeveralGoesOnPastAPlanThatChanged()
    {
        for (var i = 0; i < 3; i++) _catalog.Plans.SavePlan($"Plan {i}", "x");
        var model = Model();
        var rows = model.Rows.ToList();
        _catalog.Plans.SetStatus(rows[1].Id, PlanStatus.InProgress, 1, actor: "mcp:codex");

        model.SetMany(rows, PlanStatus.Closed);

        Assert.Equal([PlanStatus.Closed, PlanStatus.InProgress, PlanStatus.Closed],
            rows.Select(r => _catalog.Plans.GetPlan(r.Id).Plan.Status));
    }

    [Fact]
    public void TheMissingFilterIsLeftByAStatusOrWhenNothingIsMissing()
    {
        var root = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "PLAN.md");
        File.WriteAllText(file, "# Lost");
        _catalog.Scans.Scan(root);
        _catalog.Plans.SavePlan("Kept", "x");
        File.Delete(file);
        _catalog.Scans.Scan(root);
        var model = Model();

        model.ShowMissing = true;
        Assert.Equal("Lost", Assert.Single(model.Rows).Title);
        model.ToggleStatusCommand.Execute(model.Counters[0]);
        Assert.False(model.ShowMissing);
        Assert.Equal("Kept", Assert.Single(model.Rows).Title);

        model.ShowMissing = true;
        File.WriteAllText(file, "# Lost");
        _catalog.Scans.Scan(root);
        model.Reload();
        Assert.False(model.ShowMissing);
        Assert.Equal(2, model.Rows.Count);
    }

    [Fact]
    public void TheArchiveHasItsOwnFilterAndSearchReachesIt()
    {
        var done = _catalog.Plans.SavePlan("Long done", "x");
        _catalog.Plans.SetStatus(done.Id, PlanStatus.Closed, done.Revision);
        _catalog.AgeHistory(31);
        _catalog.Plans.SavePlan("Current", "x");
        var model = Model();

        Assert.Equal("Current", Assert.Single(model.Rows).Title);
        Assert.Equal((1, 1), (model.Counters[0].Count, model.ArchivedCount));
        model.Search = "Long done";
        Assert.Equal("Long done", Assert.Single(model.Rows).Title);
        model.Search = "";

        model.ShowArchived = true;
        Assert.Equal("Long done", Assert.Single(model.Rows).Title);
        model.ToggleStatusCommand.Execute(model.Counters[0]);
        Assert.False(model.ShowArchived);
        Assert.Equal("Current", Assert.Single(model.Rows).Title);

        model.Reveal(done.Id);
        Assert.True(model.ShowArchived);
        Assert.Equal(done.Id, model.Selected?.Id);

        model.SelectedArchiveOption = model.ArchiveOptions.Single(o => o.Value == "0");
        Assert.False(model.ShowArchived);
        Assert.Equal((0, 2), (_catalog.Plans.ArchiveAfterDays(), model.Rows.Count));
    }

    [Fact]
    public void OnlyAPlanSavedInTheAppIsEditedHere()
    {
        var root = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "PLAN.md"), "# File");
        _catalog.Scans.Scan(root);
        _catalog.Plans.SavePlan("Saved", "old");
        var model = Model();
        Assert.Null(model.StartEdit());

        model.Selected = model.Rows.Single(r => r.Title == "File");
        Assert.False(model.CanEdit);
        Assert.Null(model.StartEdit());

        model.Selected = model.Rows.Single(r => r.Title == "Saved");
        Assert.True(model.CanEdit);
        var edit = model.StartEdit()!;
        edit.Text = "new";
        Assert.True(edit.Save());
        model.ReloadIfChanged();
        Assert.Equal("new", model.Markdown);
    }

    [Theory]
    [InlineData("Text", "Plan")]
    [InlineData("# Another heading\n\nText", "Plan")]
    [InlineData("---\nstatus: open\n---\n# Plan\r\nText", null)]
    public void TheTitleIsShownUnlessTheTextShowsIt(string text, string? expected)
    {
        _catalog.Plans.SavePlan("Plan", text);
        var model = Model();
        model.Selected = Assert.Single(model.Rows);
        Assert.Equal(expected, model.HeaderTitle);
    }

    [Theory]
    [InlineData("exit 3", true)]
    [InlineData("echo ok", false)]
    public async Task OnlyAFailedCheckOpensItsOutput(string command, bool shown)
    {
        var root = Path.Combine(_temp, "app");
        Directory.CreateDirectory(Path.Combine(root, ".git"));
        _catalog.Scans.Scan(root);
        var plan = _catalog.Plans.SavePlan("Plan", "x", _catalog.Repositories.ListRepositories().Single().Id);
        _catalog.Verify.SetCommand(plan.Id, $"echo out && {command}");
        var model = Model();
        model.Selected = Assert.Single(model.Rows);

        await model.RunVerifyAsync(plan.Id, model.VerifyCommandText!);
        Assert.Equal(shown, model.IsVerifyOutputShown);

        model.ShowVerifyOutput = !shown;
        model.Reload();
        Assert.Equal(!shown, model.IsVerifyOutputShown);
    }

    [Fact]
    public void RevealLeavesTheWaitingFilter()
    {
        var waiting = _catalog.Plans.SavePlan("Waiting", "x");
        var other = _catalog.Plans.SavePlan("Other", "x");
        _catalog.Questions.Ask(waiting.Id, "Which?", actor: "mcp:codex");
        var model = Model();

        model.WaitingOnly = true;
        model.Reveal(other.Id);
        Assert.Equal(other.Id, model.Selected?.Id);

        model.WaitingOnly = true;
        model.ShowRepository(null);
        Assert.Equal(2, model.Rows.Count);
    }

    [Fact]
    public void SearchFindsAPlanByItsId()
    {
        var plan = _catalog.Plans.SavePlan("Login", "x");
        _catalog.Plans.SavePlan("Cart", "x");
        var model = Model();

        model.Search = plan.Id.ToLowerInvariant();

        Assert.Equal(plan.Id, Assert.Single(model.Rows).Id);
    }

    [Fact]
    public void ANewPlanIsShownWhenAFilterWouldHideIt()
    {
        _catalog.Plans.SavePlan("Old", "x");
        var model = Model();
        model.ToggleStatusCommand.Execute(model.Counters.Single(c => c.Value == PlanStatus.Closed));

        Assert.True(model.CreatePlan("New", "x", null));

        Assert.Equal("New", model.Selected?.Title);
        Assert.Contains(model.Selected!.Id, model.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANewPlanKeepsTheFiltersThatShowIt()
    {
        _catalog.Plans.SavePlan("Old", "x");
        var model = Model();
        model.ToggleStatusCommand.Execute(model.Counters.Single(c => c.Value == PlanStatus.Open));

        Assert.True(model.CreatePlan("New", "x", null));

        Assert.Equal("New", model.Selected?.Title);
        Assert.True(model.Counters.Single(c => c.Value == PlanStatus.Open).IsSelected);
    }

    [Fact]
    public void APlanThatCannotBeSavedIsReported()
    {
        var model = Model();

        Assert.False(model.CreatePlan("Big", new string('a', 3 * 1024 * 1024), null));

        Assert.Contains("2 MiB", model.Message, StringComparison.Ordinal);
        Assert.Empty(model.Rows);
    }

    [Fact]
    public async Task ACommandChangedAfterTheConfirmationDoesNotRun()
    {
        var root = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "PLAN.md");
        File.WriteAllText(file, "---\nverify: echo safe\n---\n# Plan");
        _catalog.Scans.Scan(root);
        var model = Model();
        model.Selected = Assert.Single(model.Rows);
        var (id, confirmed) = (model.Selected.Id, model.VerifyCommandText!);
        File.WriteAllText(file, "---\nverify: echo swapped\n---\n# Plan");

        await model.RunVerifyAsync(id, confirmed);

        Assert.Null(_catalog.Plans.GetPlan(id).Verify.Last);
        Assert.Equal("echo swapped", model.VerifyCommandText);
        Assert.Equal(Strings.ChangedMeanwhile, model.Message);

        await model.RunVerifyAsync(id, "echo swapped");
        Assert.True(_catalog.Plans.GetPlan(id).Verify.Last!.Passed);
    }
}
