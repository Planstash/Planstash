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

    public PlanSummary ChangeTags(
        string id, IReadOnlyCollection<string>? add = null, IReadOnlyCollection<string>? remove = null, string actor = "user")
    {
        var adding = (add ?? []).Select(TagNames.Normalize).Distinct().ToList();
        var removing = (remove ?? []).Select(TagNames.Normalize).ToHashSet();
        foreach (var tag in adding)
        {
            if (!TagNames.IsValid(tag))
                throw Invalid($"'{tag}' is not a tag: use up to {TagNames.MaxLength} letters, digits, '-' or '_'.");
            if (PlanPriority.All.Contains(tag)) throw Invalid($"'{tag}' is a priority; set the priority instead.");
        }
        return Change(id, actor, (db, key) =>
        {
            var current = db.Tags.Where(t => t.PlanId == key).ToList();
            var dropped = current.Where(t => removing.Contains(t.Name)).ToList();
            var kept = current.Select(t => t.Name).Except(dropped.Select(t => t.Name)).ToHashSet();
            var added = adding.Where(t => !kept.Contains(t)).ToList();
            if (dropped.Count == 0 && added.Count == 0) return null;
            if (kept.Count + added.Count > TagNames.MaxPerPlan) throw Invalid($"A plan has at most {TagNames.MaxPerPlan} tags.");

            // A tag removed and added in one call stays as it was.
            db.Tags.RemoveRange(dropped.Where(t => !added.Contains(t.Name)));
            db.Tags.AddRange(added.Where(t => dropped.All(d => d.Name != t)).Select(t => new TagEntity { PlanId = key, Name = t }));
            var names = kept.Concat(added).Order(StringComparer.Ordinal).ToList();
            return names.Count == 0 ? "Tags removed." : $"Tags: {string.Join(", ", names)}.";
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
        return PlanQueries.Summaries(db, PlanQueries.Visible(db))
            .Where(p => p.Group is not null)
            .GroupBy(p => p.Group!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new PlanGroup(ids[g.Key], g.Key,
                g.Count(p => p.Status == PlanStatus.Closed), g.Count(p => p.Status != PlanStatus.Cancelled)))
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public DependencyGraph Graph(string? group = null, long? repoId = null)
    {
        using var db = database.Open();
        var plans = PlanQueries.Summaries(db, PlanQueries.Visible(db).OrderBy(p => p.Id)).ToDictionary(p => PlanId.Parse(p.Id));
        var links = db.Links.AsNoTracking().ToList()
            .Where(l => plans.ContainsKey(l.PlanId) && plans.ContainsKey(l.DependsOnId))
            .ToList();
        var waitsFor = links.ToLookup(l => l.PlanId, l => l.DependsOnId);
        var waiting = links.ToLookup(l => l.DependsOnId, l => l.PlanId);

        var scope = plans.Where(p => (repoId is null || p.Value.RepoId == repoId)
                && (group is null || string.Equals(p.Value.Group, group, StringComparison.OrdinalIgnoreCase)))
            .Select(p => p.Key)
            .ToHashSet();
        var linked = scope.Where(id => waitsFor[id].Any() || waiting[id].Any()).ToList();
        var shown = Reach(linked, id => waitsFor[id]);
        shown.UnionWith(Reach(linked, id => waiting[id]));

        bool Unfinished(long id) => plans[id].Status is not (PlanStatus.Closed or PlanStatus.Cancelled);
        int Blocks(long id) =>
            Unfinished(id) ? Reach([id], next => waiting[next].Where(Unfinished)).Count - 1 : 0;

        return new(
            shown.Order().Select(id => new GraphNode(plans[id], scope.Contains(id), Blocks(id))).ToList(),
            links.Where(l => shown.Contains(l.PlanId) && shown.Contains(l.DependsOnId))
                .OrderBy(l => l.DependsOnId).ThenBy(l => l.PlanId)
                .Select(l => new GraphEdge(PlanId.Format(l.DependsOnId), PlanId.Format(l.PlanId)))
                .ToList(),
            scope.Count - linked.Count);
    }

    // The starting plans and everything that can be walked to from them.
    private static HashSet<long> Reach(IEnumerable<long> from, Func<long, IEnumerable<long>> next)
    {
        var pending = new Stack<long>(from);
        var seen = new HashSet<long>();
        while (pending.TryPop(out var current))
        {
            if (!seen.Add(current)) continue;
            foreach (var other in next(current)) pending.Push(other);
        }
        return seen;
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
            db.Scope.Require(ProfileAccess.Manage);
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
