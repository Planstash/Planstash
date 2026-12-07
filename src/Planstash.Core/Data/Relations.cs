using Microsoft.Data.Sqlite;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

/// <summary>Reads both ends of a plan's dependencies. Hidden plans are not part of them.</summary>
internal static class Relations
{
    public static List<RelatedPlan> DependenciesOf(SqliteConnection c, long plan) =>
        Load(c, "SELECT depends_on_id FROM plan_links WHERE plan_id = $p", plan);

    public static List<RelatedPlan> DependentsOf(SqliteConnection c, long plan) =>
        Load(c, "SELECT plan_id FROM plan_links WHERE depends_on_id = $p", plan);

    private static List<RelatedPlan> Load(SqliteConnection c, string ids, long plan) =>
        c.Query(PlanQueries.SelectPlans + $" AND p.id IN ({ids}) ORDER BY p.id", PlanQueries.Map, null, ("$p", plan))
            .Select(p =>
            {
                var key = PlanId.Parse(p.Id);
                var closing = p.Status == PlanStatus.Closed
                    ? c.Scalar<string>(
                        "SELECT note FROM events WHERE plan_id = $id AND to_status = 'closed' ORDER BY id DESC LIMIT 1",
                        null, ("$id", key))
                    : null;
                return new RelatedPlan(p.Id, p.Title, p.Repo, p.Status, closing,
                    ClaimStore.Notes(c, null, key, 1, NoteKind.Handoff).FirstOrDefault());
            })
            .ToList();
}
