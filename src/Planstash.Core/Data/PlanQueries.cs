using Microsoft.Data.Sqlite;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

/// <summary>The plan projection shared by the services.</summary>
internal static class PlanQueries
{
    /// <summary>Repositories of folders that are still tracked.</summary>
    public const string ActiveRepos =
        "(SELECT repos.* FROM repos JOIN roots ON roots.id = repos.root_id WHERE roots.removed_at IS NULL)";

    /// <summary>Visible plans. Ends in a WHERE clause: callers extend it with AND.</summary>
    public const string SelectPlans = $"""
        SELECT p.id, p.title, r.id, r.name, COALESCE(p.local_status, p.file_status, 'unknown'), p.file_status,
               p.source, p.rel_path, p.availability, p.revision, p.updated_at,
               k.actor, k.session_label, k.branch, k.worktree, k.head_commit, k.claimed_at, k.expires_at,
               (SELECT MAX(at) FROM plan_notes n WHERE n.plan_id = p.id), p.tasks_done, p.tasks_total, p.priority, g.name,
               -- Unfinished, visible plans this one waits for.
               (SELECT group_concat(l.depends_on_id) FROM plan_links l JOIN plans d ON d.id = l.depends_on_id
                WHERE l.plan_id = p.id AND COALESCE(d.local_status, d.file_status, 'unknown') NOT IN ('closed', 'cancelled')
                  AND d.availability <> 'excluded'
                  AND (d.source <> 'file' OR d.repo_id IN (SELECT id FROM {ActiveRepos})))
        FROM plans p
        LEFT JOIN {ActiveRepos} r ON r.id = p.repo_id
        LEFT JOIN plan_claims k ON k.plan_id = p.id
        LEFT JOIN plan_groups g ON g.id = p.group_id
        WHERE (p.source <> 'file' OR r.id IS NOT NULL) AND p.availability <> 'excluded'
        """;

    public static PlanSummary Find(SqliteConnection c, SqliteTransaction? tx, long id) =>
        c.Query(SelectPlans + " AND p.id = $id", Map, tx, ("$id", id)).SingleOrDefault()
        ?? throw new PlanstashException("not_found", $"No plan with id PL-{id}.");

    public static PlanSummary Map(SqliteDataReader r) => new(
        PlanId.Format(r.GetInt64(0)), r.GetString(1), r.Long(2), r.Text(3), r.GetString(4), r.Text(5),
        r.GetString(6), r.Text(7), r.GetString(8), r.GetInt64(9), r.GetString(10), Claim(r), r.Text(18), r.GetInt32(19), r.GetInt32(20), r.GetString(21), r.Text(22), BlockedBy(r));

    // Finished work is not blocked, whatever it once waited for.
    private static string[] BlockedBy(SqliteDataReader r) =>
        r.IsDBNull(23) || r.GetString(4) is PlanStatus.Closed or PlanStatus.Cancelled
            ? []
            : r.GetString(23).Split(',').Select(long.Parse).Order().Select(PlanId.Format).ToArray();

    private static PlanClaim? Claim(SqliteDataReader r) => r.IsDBNull(11)
        ? null
        : new(r.GetString(11), r.GetString(12), r.Text(13), r.Text(14), r.Text(15), r.GetString(16), r.GetString(17),
            ClaimStore.IsExpired(r.GetString(17)));
}
