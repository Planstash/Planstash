using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed record DecisionRow(long NoteId, string PlanId, string Title, string Meta, string Body, bool Superseded)
{
    public string ToggleText => Superseded ? Strings.RestoreDecision : Strings.MarkSuperseded;
}
