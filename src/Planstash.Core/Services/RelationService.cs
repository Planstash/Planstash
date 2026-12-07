using Microsoft.Data.Sqlite;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class RelationService(SqliteDatabase db) : IRelationService
{
    private const int MaxGroupName = 80;

    public PlanSummary AddDependency(string id, string dependsOn, string actor = "user") => Change(id, actor, (c, tx, key) =>
    {
        var other = PlanId.Parse(dependsOn);
        PlanQueries.Find(c, tx, other);
        if (other == key) throw Invalid("A plan cannot depend on itself.");
        // Following what the other plan waits for must never lead back here.
        var cycle = c.Scalar<long>("""
            WITH RECURSIVE waits(id) AS (
                SELECT $other
                UNION SELECT l.depends_on_id FROM plan_links l JOIN waits w ON l.plan_id = w.id)
            SELECT COUNT(*) FROM waits WHERE id = $plan
            """, tx, ("$other", other), ("$plan", key));
        if (cycle > 0) throw Invalid($"{dependsOn} already waits for {id}; that would be a cycle.");
        var added = c.Execute("INSERT OR IGNORE INTO plan_links (plan_id, depends_on_id) VALUES ($p, $d)", tx,
            ("$p", key), ("$d", other));
        return added > 0 ? $"Now waits for {PlanId.Format(other)}." : null;
    });

    public PlanSummary RemoveDependency(string id, string dependsOn, string actor = "user") => Change(id, actor, (c, tx, key) =>
    {
        var other = PlanId.Parse(dependsOn);
        var removed = c.Execute("DELETE FROM plan_links WHERE plan_id = $p AND depends_on_id = $d", tx, ("$p", key), ("$d", other));
        return removed > 0 ? $"No longer waits for {PlanId.Format(other)}." : null;
    });

    public PlanSummary SetPriority(string id, string priority, string actor = "user")
    {
        if (!PlanPriority.All.Contains(priority)) throw Invalid($"priority must be one of: {string.Join(", ", PlanPriority.All)}.");
        return Change(id, actor, (c, tx, key) =>
            c.Execute("UPDATE plans SET priority = $v WHERE id = $p AND priority <> $v", tx, ("$v", priority), ("$p", key)) > 0
                ? $"Priority: {priority}."
                : null);
    }

    public PlanSummary SetGroup(string id, string? group, string actor = "user")
    {
        var name = group?.Trim() ?? "";
        if (name.Length > MaxGroupName) throw Invalid($"A group name is at most {MaxGroupName} characters.");
        return Change(id, actor, (c, tx, key) =>
        {
            long? groupId = null;
            if (name.Length > 0)
            {
                c.Execute("INSERT OR IGNORE INTO plan_groups (name) VALUES ($n)", tx, ("$n", name));
                groupId = c.Scalar<long>("SELECT id FROM plan_groups WHERE name = $n", tx, ("$n", name));
            }
            var changed = c.Execute("UPDATE plans SET group_id = $g WHERE id = $p AND group_id IS NOT $g", tx,
                ("$g", groupId), ("$p", key));
            return changed == 0 ? null : name.Length > 0 ? $"Group: {name}." : "Removed from its group.";
        });
    }

    public IReadOnlyList<PlanGroup> ListGroups()
    {
        using var c = db.Open();
        var ids = c.Query("SELECT name, id FROM plan_groups", r => (Name: r.GetString(0), Id: r.GetInt64(1)))
            .ToDictionary(x => x.Name, x => x.Id, StringComparer.OrdinalIgnoreCase);
        return c.Query(PlanQueries.SelectPlans, PlanQueries.Map)
            .Where(p => p.Group is not null)
            .GroupBy(p => p.Group!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new PlanGroup(ids[g.Key], g.Key,
                g.Count(p => p.Status == PlanStatus.Closed), g.Count(p => p.Status != PlanStatus.Cancelled)))
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // A change that did something is noted on the plan, so that history says who arranged it.
    private PlanSummary Change(string id, string actor, Func<SqliteConnection, SqliteTransaction, long, string?> action)
    {
        var key = PlanId.Parse(id);
        return db.Write((c, tx) =>
        {
            PlanQueries.Find(c, tx, key);
            if (action(c, tx, key) is { } what)
            {
                ClaimStore.AddNote(c, tx, key, actor, null, NoteKind.Change, what, null, null);
                c.Touch(tx);
            }
            return PlanQueries.Find(c, tx, key);
        });
    }

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
