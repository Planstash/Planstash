using Planstash.Core.Documents;

namespace Planstash.Tests;

public sealed class PlanTemplateTests
{
    [Theory]
    [InlineData(PlanTemplates.BugFix)]
    [InlineData(PlanTemplates.Feature)]
    [InlineData(PlanTemplates.Migration)]
    [InlineData(PlanTemplates.Research)]
    public void EveryTemplateHasAnUnfinishedChecklistAndAcceptanceCriteria(string template)
    {
        var text = PlanTemplates.Apply(template, "");

        Assert.StartsWith("## Checklist\n\n- [ ] ", text);
        Assert.Contains("\n\n## Acceptance criteria\n\n- ", text);
        var document = PlanDocument.Parse(text, "t");
        Assert.Equal(0, document.TasksDone);
        Assert.True(document.TasksTotal > 0);
    }

    [Fact]
    public void TheSectionsFollowTheText() =>
        Assert.StartsWith("Login fails.\n\n## Checklist\n", PlanTemplates.Apply(PlanTemplates.BugFix, "Login fails.\n\n"));

    [Fact]
    public void ASectionTheTextAlreadyHasIsNotAddedAgain()
    {
        var text = PlanTemplates.Apply(PlanTemplates.Feature, "### acceptance criteria\r\n\r\n- mine\r\n");

        Assert.Contains("## Checklist", text);
        Assert.DoesNotContain("## Acceptance criteria", text);
        Assert.Equal(text, PlanTemplates.Apply(PlanTemplates.Feature, text));
    }
}
