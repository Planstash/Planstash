using Planstash.Core.Models;
using Planstash.Desktop.Resources;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class PlanEditTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-edit-").FullName;
    private readonly TestCatalog _catalog;

    public PlanEditTests() => _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private (string Title, string? Text) Stored(string id) => (_catalog.Plans.GetPlan(id).Plan.Title, _catalog.Plans.GetPlan(id).Markdown);

    [Fact]
    public void TitleAndTextAreSaved()
    {
        var plan = _catalog.Plans.SavePlan("Old", "- [ ] one");
        var edit = new PlanEditViewModel(_catalog.Plans, plan.Id);
        Assert.False(edit.IsChanged);

        (edit.Title, edit.Text) = ("New", "- [x] one");
        Assert.True(edit.IsChanged);
        Assert.True(edit.Save());

        Assert.False(edit.IsChanged);
        Assert.Equal(("New", "- [x] one"), Stored(plan.Id));
        Assert.Equal(1, _catalog.Plans.GetPlan(plan.Id).Plan.TasksDone);
    }

    [Fact]
    public void AStatusChangeInTheMeantimeDoesNotStandInTheWay()
    {
        var plan = _catalog.Plans.SavePlan("Plan", "old");
        var edit = new PlanEditViewModel(_catalog.Plans, plan.Id) { Text = "new" };
        _catalog.Plans.SetStatus(plan.Id, PlanStatus.InProgress, plan.Revision, actor: "mcp:codex");

        Assert.True(edit.Save());
        Assert.Equal("new", Stored(plan.Id).Text);
    }

    [Fact]
    public void ATextWrittenInTheMeantimeIsReplacedOnlyAfterAWarning()
    {
        var plan = _catalog.Plans.SavePlan("Plan", "old");
        var edit = new PlanEditViewModel(_catalog.Plans, plan.Id) { Text = "mine" };
        plan = _catalog.Plans.UpdatePlan(plan.Id, "theirs", plan.Revision, actor: "mcp:codex");

        Assert.False(edit.Save());
        Assert.Equal((Strings.EditConflict, "mine", "theirs"), (edit.Message, edit.Text, Stored(plan.Id).Text));

        _catalog.Plans.UpdatePlan(plan.Id, "theirs again", plan.Revision, actor: "mcp:codex");
        Assert.False(edit.Save());
        Assert.Equal("theirs again", Stored(plan.Id).Text);

        Assert.True(edit.Save());
        Assert.Equal("mine", Stored(plan.Id).Text);
    }

    [Fact]
    public void ARefusedTextStaysInTheEditor()
    {
        var plan = _catalog.Plans.SavePlan("Plan", "old");
        var large = new string('x', 3 * 1024 * 1024);
        var edit = new PlanEditViewModel(_catalog.Plans, plan.Id) { Text = large };

        Assert.False(edit.Save());
        Assert.NotNull(edit.Message);
        Assert.True(edit.IsChanged);
        edit.Title = " ";
        Assert.False(edit.CanSave || edit.Save());
        Assert.Equal(("Plan", "old"), Stored(plan.Id));
    }

    [Fact]
    public void WhoHoldsThePlanIsShown()
    {
        var plan = _catalog.Plans.SavePlan("Plan", "old");
        Assert.Null(new PlanEditViewModel(_catalog.Plans, plan.Id).ClaimText);

        _catalog.Claims.Claim(plan.Id, new ClaimRequest("session"), "mcp:codex");

        Assert.Contains("Codex", new PlanEditViewModel(_catalog.Plans, plan.Id).ClaimText, StringComparison.Ordinal);
    }
}
