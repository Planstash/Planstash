using Microsoft.EntityFrameworkCore;
using Planstash.Core.Data.Entities;

namespace Planstash.Core.Data;

internal static class ContextExtensions
{
    /// <summary>Timestamps are stored as round-trip UTC text, which also sorts by time.</summary>
    public static string Now() => DateTime.UtcNow.ToString("O");

    /// <summary>Lets open windows notice that something changed. Part of the surrounding transaction.</summary>
    public static void Touch(this PlanstashDbContext db) =>
        db.Meta.Where(m => m.Key == PlanstashDbContext.ChangeSequence)
            .ExecuteUpdate(s => s.SetProperty(m => m.Value, m => m.Value + 1));

    public static void AddEvent(this PlanstashDbContext db, long plan, string? from, string to, string actor, string? note) =>
        db.Events.Add(new EventEntity { PlanId = plan, At = Now(), FromStatus = from, ToStatus = to, Actor = actor, Note = note });
}
