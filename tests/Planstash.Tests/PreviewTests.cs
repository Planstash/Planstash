using Planstash.Core.Models;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class PreviewTests
{
    private static RepositoryPreviewRow Row(RepoRules? rules = null) => new(new RepositoryPreview(
        "/code/app", "app", "app", IsLinked: false, rules ?? RepoRules.Default,
        [new("PLAN.md", "Plan", null, IsDefault: true), new("README.md", "Readme", null, IsDefault: false)]));

    private static string Ticked(RepositoryPreviewRow row) => string.Join(',', row.Files.Where(f => f.IsSelected).Select(f => f.Path));

    [Fact]
    public void RemovingAPatternRemovesWhatOnlyItTicked()
    {
        var row = Row();
        row.IncludeText = "*.md";
        Assert.Equal("PLAN.md,README.md", Ticked(row));

        row.IncludeText = "";

        Assert.Equal("PLAN.md", Ticked(row));
        var rules = row.ToRules();
        Assert.Empty(rules.Include);
        Assert.Empty(rules.Exclude);
    }

    [Fact]
    public void TheUsersOwnTicksSurvivePatternEditsAndAreSaved()
    {
        var row = Row();
        row.Files[0].IsSelected = false;
        row.Files[1].IsSelected = true;
        row.IncludeText = "docs/";
        row.IncludeText = "";

        var rules = row.ToRules();

        Assert.Equal(["README.md"], rules.Include);
        Assert.Equal(["PLAN.md"], rules.Exclude);
        Assert.Equal("README.md", Ticked(Row(rules)));
    }
}
