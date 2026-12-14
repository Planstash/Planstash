using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Planstash.Core.Data.Entities;

namespace Planstash.Core.Data;

/// <summary>Earlier texts of a plan, so that a change can be shown. Only the newest few are kept.</summary>
internal static class VersionStore
{
    public const int Kept = 10;

    public static void Record(PlanstashDbContext db, long planId, string text)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        var latest = db.Versions.Where(v => v.PlanId == planId).OrderByDescending(v => v.Id).Select(v => v.Hash).FirstOrDefault();
        if (latest == hash) return;
        db.Versions.Add(new VersionEntity { PlanId = planId, At = ContextExtensions.Now(), Hash = hash, Text = text });
        db.SaveChanges();
        Trim(db, planId);
    }

    public static void Trim(PlanstashDbContext db, long planId) =>
        db.Versions.Where(v => v.PlanId == planId
            && !db.Versions.Where(k => k.PlanId == planId).OrderByDescending(k => k.Id).Take(Kept).Any(k => k.Id == v.Id))
            .ExecuteDelete();
}
