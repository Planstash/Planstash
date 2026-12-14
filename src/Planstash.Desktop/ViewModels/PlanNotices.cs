using Planstash.Core.Models;
using Planstash.Desktop.Formatting;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>Something worth telling the user about while the window is out of sight.</summary>
public sealed record PlanNotice(string Title, string Body);

/// <summary>
/// Compares each reading of the catalog with the one before it, so an event is reported once. The first
/// reading only sets the baseline.
/// </summary>
internal sealed class PlanNotices(Func<string, IReadOnlyList<PlanNote>> notes)
{
    private Dictionary<string, PlanSummary>? _known;

    public IReadOnlyList<PlanNotice> Observe(IReadOnlyList<PlanSummary> plans)
    {
        var before = _known;
        _known = plans.ToDictionary(p => p.Id);
        var found = new List<PlanNotice>();
        if (before is null) return found;

        foreach (var plan in plans)
        {
            if (plan.Availability == Availability.Missing || !before.TryGetValue(plan.Id, out var old)) continue;
            var body = $"{plan.Id} · {plan.Title}";
            if (old.Claim is { } claim && claim.Actor.StartsWith("mcp:", StringComparison.Ordinal)
                && plan.Claim?.ClaimedAt != claim.ClaimedAt && LeftHandoff(plan, old, claim))
                found.Add(new(Localizer.Format(Strings.NotifyReleased, HistoryFormatter.Actor(claim.Actor)), body));
            // A blocker that dropped out of the catalog, with its folder, finished nothing.
            if (old.BlockedBy.Count > 0 && plan.BlockedBy.Count == 0
                && plan.Status is not (PlanStatus.Closed or PlanStatus.Cancelled)
                && old.BlockedBy.All(_known.ContainsKey))
                found.Add(new(Strings.NotifyUnblocked, body));
            if (plan.Waiting && !old.Waiting) found.Add(new(Strings.NotifyQuestion, body));
            if (plan.Claim is { IsStale: true } && old.Claim is not { IsStale: true })
                found.Add(new(Strings.NotifyStale, body));
        }
        return found;
    }

    // A release leaves a handoff note; a claim the user ends, or a status change, does not.
    private bool LeftHandoff(PlanSummary plan, PlanSummary old, PlanClaim claim) =>
        plan.LastNoteAt != old.LastNoteAt
        && notes(plan.Id).Any(n => n.Kind == NoteKind.Handoff && n.Actor == claim.Actor
            && string.CompareOrdinal(n.At, old.LastNoteAt) > 0 && string.CompareOrdinal(n.At, claim.ClaimedAt) >= 0);
}
