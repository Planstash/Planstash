using Planstash.Core.Exceptions;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class SplitViewModelTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-split-vm-").FullName;
    private readonly TestCatalog _catalog;

    public SplitViewModelTests() => _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private string Plan(string markdown) => _catalog.Plans.SavePlan("Payments", markdown).Id;

    [Fact]
    public void EveryLevelTwoSectionIsOfferedAndOnlyTheCheckedOnesBecomePlans()
    {
        var id = Plan("# Payments\n\nIntro.\n\n## Rules\n\nRule text.\n\n## API\n\nEndpoint text.\n");
        var model = new SplitViewModel(_catalog.Splits, id);

        Assert.Equal(["Rules", "API"], model.Sections.Select(s => s.Title));
        Assert.Equal("Rule text.", model.Sections[0].Preview);
        Assert.True(model.HasSections);
        Assert.Null(model.Notice);

        model.Sections[1].IsChecked = false;
        model.GroupName = "  ";
        var result = model.Split();

        var child = Assert.Single(result.Children);
        Assert.Equal("Rules", child.Title);
        Assert.Equal("Payments", child.Group);
    }

    [Fact]
    public void NothingCheckedIsRefusedAndAPlanWithoutSectionsSaysSo()
    {
        var id = Plan("## Only\n\ntext");
        var model = new SplitViewModel(_catalog.Splits, id);
        model.Sections[0].IsChecked = false;
        Assert.Equal("invalid_input", Assert.Throws<PlanstashException>(() => model.Split()).Code);

        var flat = new SplitViewModel(_catalog.Splits, Plan("no headings here"));
        Assert.False(flat.HasSections);
        Assert.NotNull(flat.Notice);
        Assert.Equal(2, _catalog.Plans.AllPlans().Count);
    }
}
