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
               (SELECT MAX(at) FROM plan_notes n WHERE n.plan_id = p.id), p.tasks_done, p.tasks_total
        FROM plans p
        LEFT JOIN {ActiveRepos} r ON r.id = p.repo_id
        LEFT JOIN plan_claims k ON k.plan_id = p.id
        WHERE (p.source <> 'file' OR r.id IS NOT NULL) AND p.availability <> 'excluded'
        """;

    public static PlanSummary Find(SqliteConnection c, SqliteTransaction? tx, long id) =>
        c.Query(SelectPlans + " AND p.id = $id", Map, tx, ("$id", id)).SingleOrDefault()
        ?? throw new PlanstashException("not_found", $"No plan with id PL-{id}.");

    public static PlanSummary Map(SqliteDataReader r) => new(
        PlanId.Format(r.GetInt64(0)), r.GetString(1), r.Long(2), r.Text(3), r.GetString(4), r.Text(5),
        r.GetString(6), r.Text(7), r.GetString(8), r.GetInt64(9), r.GetString(10), Claim(r), r.Text(18), r.GetInt32(19), r.GetInt32(20));

    private static PlanClaim? Claim(SqliteDataReader r) => r.IsDBNull(11)
        ? null
        : new(r.GetString(11), r.GetString(12), r.Text(13), r.Text(14), r.Text(15), r.GetString(16), r.GetString(17),
            ClaimStore.IsExpired(r.GetString(17)));
}
