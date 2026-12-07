using Microsoft.EntityFrameworkCore;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Data.Entities;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class RelationService(CatalogDatabase database) : IRelationService
{
    private const int MaxGroupName = 80;

    public PlanSummary AddDependency(string id, string dependsOn, string actor = "user") => Change(id, actor, (db, key) =>
    {
        var other = PlanId.Parse(dependsOn);
        PlanQueries.Find(db, other);
        if (other == key) throw Invalid("A plan cannot depend on itself.");
        if (Waits(db, other, key)) throw Invalid($"{dependsOn} already waits for {id}; that would be a cycle.");
        if (db.Links.Any(l => l.PlanId == key && l.DependsOnId == other)) return null;
        db.Links.Add(new LinkEntity { PlanId = key, DependsOnId = other });
        return $"Now waits for {PlanId.Format(other)}.";
    });

    public PlanSummary RemoveDependency(string id, string dependsOn, string actor = "user") => Change(id, actor, (db, key) =>
    {
        var other = PlanId.Parse(dependsOn);
        var removed = db.Links.Where(l => l.PlanId == key && l.DependsOnId == other).ExecuteDelete();
        return removed > 0 ? $"No longer waits for {PlanId.Format(other)}." : null;
    });

    public PlanSummary SetPriority(string id, string priority, string actor = "user")
    {
        if (!PlanPriority.All.Contains(priority)) throw Invalid($"priority must be one of: {string.Join(", ", PlanPriority.All)}.");
        return Change(id, actor, (db, key) =>
        {
            var plan = db.Plans.Single(p => p.Id == key);
            if (plan.Priority == priority) return null;
            plan.Priority = priority;
            return $"Priority: {priority}.";
        });
    }

    public PlanSummary SetGroup(string id, string? group, string actor = "user")
    {
        var name = group?.Trim() ?? "";
        if (name.Length > MaxGroupName) throw Invalid($"A group name is at most {MaxGroupName} characters.");
        return Change(id, actor, (db, key) =>
        {
            GroupEntity? target = null;
            if (name.Length > 0)
            {
                // The column compares without case, so "payment flow" finds "Payment flow".
                target = db.Groups.FirstOrDefault(g => g.Name == name);
                if (target is null)
                {
                    db.Groups.Add(target = new GroupEntity { Name = name });
                    db.SaveChanges();
                }
            }
            var plan = db.Plans.Single(p => p.Id == key);
            if (plan.GroupId == target?.Id) return null;
            plan.GroupId = target?.Id;
            return target is null ? "Removed from its group." : $"Group: {name}.";
        });
    }

    public IReadOnlyList<PlanGroup> ListGroups()
    {
        using var db = database.Open();
        var ids = db.Groups.AsNoTracking().ToDictionary(g => g.Name, g => g.Id, StringComparer.OrdinalIgnoreCase);
        return PlanQueries.Summaries(PlanQueries.Visible(db))
            .Where(p => p.Group is not null)
            .GroupBy(p => p.Group!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new PlanGroup(ids[g.Key], g.Key,
                g.Count(p => p.Status == PlanStatus.Closed), g.Count(p => p.Status != PlanStatus.Cancelled)))
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // Following what <paramref name="from"/> waits for: does it lead to <paramref name="target"/>?
    private static bool Waits(PlanstashDbContext db, long from, long target)
    {
        var links = db.Links.AsNoTracking().ToList().ToLookup(l => l.PlanId, l => l.DependsOnId);
        var pending = new Stack<long>([from]);
        var seen = new HashSet<long>();
        while (pending.TryPop(out var current))
        {
            if (current == target) return true;
            if (!seen.Add(current)) continue;
            foreach (var next in links[current]) pending.Push(next);
        }
        return false;
    }

    // A change that did something is noted on the plan, so that history says who arranged it.
    private PlanSummary Change(string id, string actor, Func<PlanstashDbContext, long, string?> action)
    {
        var key = PlanId.Parse(id);
        return database.Write(db =>
        {
            PlanQueries.Find(db, key);
            if (action(db, key) is { } what)
            {
                ClaimStore.AddNote(db, key, actor, null, NoteKind.Change, what, null, null);
                db.SaveChanges();
                db.Touch();
            }
            return PlanQueries.Find(db, key);
        });
    }

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
