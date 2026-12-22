using System.Globalization;
using Planstash.Core.Data.Entities;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

/// <summary>The plan projection and visibility rules shared by the services.</summary>
internal static class PlanQueries
{
    /// <summary>Repositories of folders that are still tracked.</summary>
    public static IQueryable<RepoEntity> ActiveRepos(PlanstashDbContext db)
    {
        var repos = db.Repos.Where(r => r.Root.RemovedAt == null);
        return db.Scope.RepoIds is { } ids ? repos.Where(r => ids.Contains(r.Id)) : repos;
    }

    /// <summary>File plans of removed folders and files the rules leave out are hidden.</summary>
    public static IQueryable<PlanEntity> Visible(PlanstashDbContext db) => Scoped(db, Tracked(db));

    public static IQueryable<PlanEntity> Tracked(PlanstashDbContext db) =>
        db.Plans.Where(p => p.Availability != "excluded"
            && (p.Source != "file" || (p.Repo != null && p.Repo.Root.RemovedAt == null)));

    public static IQueryable<PlanEntity> Scoped(PlanstashDbContext db, IQueryable<PlanEntity> plans)
    {
        if (db.Scope.RepoIds is not { } ids) return plans;
        var unassigned = db.Scope.IncludeUnassigned;
        return plans.Where(p => p.RepoId == null ? unassigned : ids.Contains(p.RepoId.Value));
    }

    /// <summary>How long a finished plan stays in the lists, in days. Zero keeps it there.</summary>
    public static int ArchiveAfterDays(PlanstashDbContext db) =>
        (int)(db.Meta.Where(m => m.Key == PlanstashDbContext.ArchiveDays).Select(m => (long?)m.Value).SingleOrDefault()
            ?? PlanArchive.DefaultDays);

    public static List<PlanSummary> Summaries(PlanstashDbContext db, IQueryable<PlanEntity> plans)
    {
        var days = ArchiveAfterDays(db);
        var cutoff = days == 0 ? null : DateTime.UtcNow.AddDays(-days).ToString("O", CultureInfo.InvariantCulture);
        return plans.Select(p => new
        {
            Plan = p,
            RepoId = p.Repo != null && p.Repo.Root.RemovedAt == null ? p.RepoId : null,
            Repo = p.Repo != null && p.Repo.Root.RemovedAt == null ? p.Repo.Name : null,
            Group = p.Group != null ? p.Group.Name : null,
            p.Claim,
            Tags = p.Tags.Select(t => t.Name).ToList(),
            LastNoteAt = p.Notes.Max(n => (string?)n.At),
            Waiting = db.Questions.Any(q => q.PlanId == p.Id && q.AnsweredAt == null),
            // When the plan last went from unfinished to finished, so that closed to cancelled keeps the date.
            Finished = db.Events
                .Where(e => e.PlanId == p.Id && (e.ToStatus == "closed" || e.ToStatus == "cancelled")
                    && (e.FromStatus == null || (e.FromStatus != "closed" && e.FromStatus != "cancelled")))
                .OrderByDescending(e => e.Id)
                .Select(e => new { e.At, e.FromStatus })
                .FirstOrDefault(),
            // Unfinished, visible plans this one waits for.
            BlockedBy = p.Dependencies
                .Where(l => (l.DependsOn.LocalStatus ?? l.DependsOn.FileStatus ?? "unknown") != "closed"
                    && (l.DependsOn.LocalStatus ?? l.DependsOn.FileStatus ?? "unknown") != "cancelled"
                    && l.DependsOn.Availability != "excluded"
                    && (l.DependsOn.Source != "file" || l.DependsOn.Repo!.Root.RemovedAt == null))
                .Select(l => l.DependsOnId)
                .ToList(),
        })
        .ToList()
        .Select(x =>
        {
            var p = x.Plan;
            var status = p.LocalStatus ?? p.FileStatus ?? PlanStatus.Unknown;
            var claim = x.Claim is not { } k
                ? null
                : new PlanClaim(k.Actor, k.SessionLabel, k.Branch, k.Worktree, k.HeadCommit, k.ClaimedAt, k.ExpiresAt,
                    ClaimStore.IsExpired(k.ExpiresAt));
            // Finished work is not blocked, whatever it once waited for.
            var finished = status is PlanStatus.Closed or PlanStatus.Cancelled;
            string[] blockedBy = finished
                ? []
                : x.BlockedBy.Order().Select(PlanId.Format).ToArray();
            // A file that was already finished when a scan found it closed no later than it was last written.
            var finishedAt = x.Finished is not { } f ? null
                : f.FromStatus is null && string.CompareOrdinal(p.UpdatedAt, f.At) < 0 ? p.UpdatedAt
                : f.At;
            var archived = cutoff is not null && finishedAt is not null
                && finished
                && string.CompareOrdinal(finishedAt, cutoff) <= 0;
            return new PlanSummary(PlanId.Format(p.Id), p.Title, x.RepoId, x.Repo, status, p.FileStatus, p.Source, p.RelPath,
                p.Availability, p.Revision, p.UpdatedAt, claim, x.LastNoteAt, p.TasksDone, p.TasksTotal, p.Priority, x.Group,
                blockedBy, x.Tags.Order(StringComparer.Ordinal).ToArray(), archived, x.Waiting && !finished);
        })
        .ToList();
    }

    public static PlanSummary Find(PlanstashDbContext db, long id) =>
        Summaries(db, Visible(db).Where(p => p.Id == id)).SingleOrDefault()
        ?? throw new PlanstashException("not_found", $"No plan with id PL-{id}.");
}
