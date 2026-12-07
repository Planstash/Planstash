using Microsoft.Data.Sqlite;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class AccessLog(SqliteDatabase db) : IAccessLog
{
    public void RecordAccess(string id, string actor)
    {
        var key = PlanId.Parse(id);
        try
        {
            using var c = db.Open();
            c.Execute("INSERT INTO accesses (plan_id, at, actor) SELECT id, $at, $a FROM plans WHERE id = $id", null,
                ("$at", SqlExtensions.Now()), ("$a", actor), ("$id", key));
        }
        catch (SqliteException e) when (e.SqliteErrorCode is 5 or 6)
        {
        }
    }

    public IReadOnlyList<PlanAccess> ListAccesses(string id)
    {
        using var c = db.Open();
        return Read(c, PlanId.Parse(id));
    }

    public static List<PlanAccess> Read(SqliteConnection c, long id) =>
        c.Query("SELECT at, actor FROM accesses WHERE plan_id = $id ORDER BY id DESC LIMIT 50",
            r => new PlanAccess(r.GetString(0), r.GetString(1)), null, ("$id", id));
}
