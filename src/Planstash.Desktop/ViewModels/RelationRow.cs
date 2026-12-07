using Planstash.Core.Models;
using Planstash.Desktop.Localization;

namespace Planstash.Desktop.ViewModels;

public sealed record RelationRow(RelatedPlan Plan)
{
    public string Id => Plan.Id;

    public string Text => string.Join(" · ", new[] { Plan.Id, Plan.Title, Plan.Repo, Localizer.Status(Plan.Status) }.OfType<string>());

    /// <summary>What its worker left for whoever comes after.</summary>
    public string? Note => Plan.ClosingNote ?? Plan.LastHandoff?.Body;
}
