using Microsoft.Data.Sqlite;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

/// <summary>The plan projection shared by the services.</summary>
internal static class PlanQueries
{
    public const string SelectPlans = """
        SELECT p.id, p.title, p.repo_id, r.name, COALESCE(p.local_status, p.file_status, 'unknown'), p.file_status,
               p.source, p.rel_path, p.availability, p.revision, p.updated_at
        FROM plans p LEFT JOIN repos r ON r.id = p.repo_id
        """;

    public static PlanSummary Find(SqliteConnection c, SqliteTransaction? tx, long id) =>
        c.Query(SelectPlans + " WHERE p.id = $id", Map, tx, ("$id", id)).SingleOrDefault()
        ?? throw new PlanstashException("not_found", $"No plan with id PL-{id}.");

    public static PlanSummary Map(SqliteDataReader r) => new(
        PlanId.Format(r.GetInt64(0)), r.GetString(1), r.Long(2), r.Text(3), r.GetString(4), r.Text(5),
        r.GetString(6), r.Text(7), r.GetString(8), r.GetInt64(9), r.GetString(10));
}
