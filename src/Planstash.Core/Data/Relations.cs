using Planstash.Core.Models;

namespace Planstash.Core.Data;

/// <summary>Reads both ends of a plan's dependencies. Hidden plans are not part of them.</summary>
internal static class Relations
{
    public static List<RelatedPlan> DependenciesOf(PlanstashDbContext db, long plan) =>
        Load(db, db.Links.Where(l => l.PlanId == plan).Select(l => l.DependsOnId).ToList());

    public static List<RelatedPlan> DependentsOf(PlanstashDbContext db, long plan) =>
        Load(db, db.Links.Where(l => l.DependsOnId == plan).Select(l => l.PlanId).ToList());

    private static List<RelatedPlan> Load(PlanstashDbContext db, List<long> ids)
    {
        var visible = PlanQueries.Visible(db).Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToHashSet();
        return PlanQueries.Summaries(db, PlanQueries.Tracked(db).Where(p => ids.Contains(p.Id)).OrderBy(p => p.Id))
            .Select(p =>
            {
                var key = PlanId.Parse(p.Id);
                if (!visible.Contains(key))
                    return new RelatedPlan(p.Id, "(outside this profile)", null, p.Status, null, null);
                var closing = p.Status == PlanStatus.Closed
                    ? db.Events.Where(e => e.PlanId == key && e.ToStatus == "closed")
                        .OrderByDescending(e => e.Id).Select(e => e.Note).FirstOrDefault()
                    : null;
                return new RelatedPlan(p.Id, p.Title, p.Repo, p.Status, closing,
                    ClaimStore.Notes(db, key, 1, NoteKind.Handoff).FirstOrDefault());
            })
            .ToList();
    }
}
