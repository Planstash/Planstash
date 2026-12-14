using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Data.Entities;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class AccessLog(CatalogDatabase database) : IAccessLog
{
    public void RecordAccess(string id, string actor)
    {
        var key = PlanId.Parse(id);
        try
        {
            using var db = database.Open();
            if (!PlanQueries.Visible(db).Any(p => p.Id == key)) return;
            db.Accesses.Add(new AccessEntity { PlanId = key, At = ContextExtensions.Now(), Actor = actor });
            db.SaveChanges();
        }
        catch (Exception e) when (CatalogDatabase.IsBusy(e))
        {
        }
    }

    public IReadOnlyList<PlanAccess> ListAccesses(string id)
    {
        using var db = database.Open();
        return Read(db, PlanId.Parse(id));
    }

    [SuppressMessage("Globalization", "CA1309:Use ordinal string comparison",
        Justification = "Translated to SQL, where text compares by bytes.")]
    public void Prune(TimeSpan age)
    {
        var limit = (DateTime.UtcNow - age).ToString("O");
        using var db = database.Open();
        db.Accesses.Where(a => string.Compare(a.At, limit) < 0).ExecuteDelete();
    }

    public static List<PlanAccess> Read(PlanstashDbContext db, long id) =>
        db.Accesses.Where(a => a.PlanId == id).OrderByDescending(a => a.Id).Take(50)
            .Select(a => new PlanAccess(a.At, a.Actor))
            .ToList();
}
