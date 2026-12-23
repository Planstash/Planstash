using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Data.Entities;
using Planstash.Core.Documents;
using Planstash.Core.Exceptions;
using Planstash.Core.Files;
using Planstash.Core.Models;
using Planstash.Core.Scanning;
using Planstash.Core.Similarity;

namespace Planstash.Core.Services;

internal sealed class PlanService(CatalogDatabase database, IStalenessService staleness) : IPlanService
{
    private readonly ConcurrentDictionary<long, (string Hash, string Body)> _bodies = new();

    public IReadOnlySet<string> SearchContent(string query, CompareInfo? compare = null)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        query = query.Trim();
        if (query.Length < 2) return found;
        compare ??= CultureInfo.InvariantCulture.CompareInfo;

        using var db = database.Open();
        var rows = PlanQueries.Scoped(db, db.Plans).Where(p => p.Availability == Availability.Ok)
            .Select(p => new { p.Id, p.Markdown, Repo = p.Repo != null ? p.Repo.Path : null, p.RelPath, p.ContentHash })
            .ToList();
        foreach (var row in rows)
        {
            var body = row.Markdown;
            if (body is null && row is { Repo: not null, RelPath: not null, ContentHash: not null })
            {
                if (_bodies.TryGetValue(row.Id, out var cached) && cached.Hash == row.ContentHash) body = cached.Body;
                else if (SafePath.TryRead(row.Repo, row.RelPath) is { } text) _bodies[row.Id] = (row.ContentHash, body = text);
            }
            if (body is not null && compare.IndexOf(body, query, CompareOptions.IgnoreCase) >= 0)
                found.Add(PlanId.Format(row.Id));
        }
        return found;
    }

    public PlanPage ListPlans(
        long? repoId = null,
        IReadOnlyCollection<string>? statuses = null,
        string? query = null,
        int limit = 25,
        string? cursor = null,
        bool includeMissing = false,
        string? group = null,
        string? priority = null,
        IReadOnlyCollection<string>? tags = null,
        bool archived = false,
        bool stale = false,
        bool waiting = false)
    {
        var wanted = (tags ?? []).Select(TagNames.Normalize).ToList();
        if (priority is not null && !PlanPriority.All.Contains(priority))
            throw Invalid($"priority must be one of: {string.Join(", ", PlanPriority.All)}.");
        if (limit is < 1 or > 100) throw Invalid("limit must be between 1 and 100.");
        foreach (var status in statuses ?? [])
            if (status != PlanStatus.Unknown && !PlanStatus.Settable.Contains(status))
                throw Invalid($"Unknown status '{status}'.");
        var after = cursor is null ? (Rank: int.MaxValue, Id: long.MaxValue) : ParseCursor(cursor);

        using var db = database.Open();
        CatalogRules.RequireInitialized(db);
        var inText = SearchContent(query ?? "");
        var all = Ordered(PlanQueries.Summaries(db, PlanQueries.Visible(db)))
            .Where(p => (repoId is null || p.RepoId == repoId)
                && (group is null || string.Equals(p.Group, group.Trim(), StringComparison.OrdinalIgnoreCase))
                && (statuses is not { Count: > 0 } || statuses.Contains(p.Status))
                && (includeMissing || p.Availability != Availability.Missing)
                // A search looks everywhere; without one the archive is a list of its own.
                && (archived ? p.Archived : !p.Archived || !string.IsNullOrWhiteSpace(query))
                && (priority is null || p.Priority == priority)
                && (!waiting || p.Waiting)
                && wanted.All(p.Tags.Contains)
                && (CatalogRules.Matches(query, p.Title, p.Repo, p.Path) || inText.Contains(p.Id)))
            .ToList();
        if (stale)
        {
            var judged = staleness.ForPlans(all);
            all = all.Where(p => judged.TryGetValue(p.Id, out var s) && s.MayBeOutdated).ToList();
        }
        var rest = all.Where(p => PlanOrder.Rank(p) < after.Rank
            || (PlanOrder.Rank(p) == after.Rank && PlanId.Parse(p.Id) < after.Id)).ToList();
        var page = rest.Take(limit).ToList();
        return new(page, all.Count, rest.Count > page.Count ? $"{PlanOrder.Rank(page[^1])}:{page[^1].Id}" : null);
    }

    // The cursor holds the place of the last plan in the order, not only its id.
    private static (int Rank, long Id) ParseCursor(string cursor) =>
        cursor.Split(':') is [var rank, var id] && int.TryParse(rank, CultureInfo.InvariantCulture, out var value)
            ? (value, PlanId.Parse(id))
            : throw Invalid("cursor is not one that list_plans returned.");

    private static List<PlanSummary> Ordered(IEnumerable<PlanSummary> plans) =>
        plans.OrderByDescending(PlanOrder.Rank).ThenByDescending(p => PlanId.Parse(p.Id)).ToList();

    public IReadOnlyList<ReadyPlan> ReadyPlans(long? repoId = null, int limit = 1)
    {
        if (limit is < 1 or > 20) throw Invalid("limit must be between 1 and 20.");
        using var db = database.Open();
        CatalogRules.RequireInitialized(db);
        var all = PlanQueries.Summaries(db, PlanQueries.Visible(db));
        var unblocks = all.SelectMany(p => p.BlockedBy).CountBy(id => id).ToDictionary();
        var handoffs = db.Notes.Where(n => n.Kind == NoteKind.Handoff).Select(n => n.PlanId).Distinct().ToHashSet();

        return all
            .Where(p => (repoId is null || p.RepoId == repoId)
                && p.Availability == Availability.Ok
                && p.BlockedBy.Count == 0
                && !p.Waiting
                && p.Claim is null or { IsStale: true })
            .Select(p => new ReadyPlan(p,
                p.Status == PlanStatus.InProgress && (p.Claim is not null || handoffs.Contains(PlanId.Parse(p.Id))),
                unblocks.GetValueOrDefault(p.Id)))
            .Where(r => r.Plan.Status == PlanStatus.Open || r.HandedOver)
            .OrderByDescending(r => PlanOrder.Rank(r.Plan))
            .ThenByDescending(r => r.HandedOver)
            .ThenByDescending(r => r.Unblocks)
            .ThenBy(r => PlanId.Parse(r.Plan.Id))
            .Take(limit)
            .ToList();
    }

    public int ArchiveAfterDays()
    {
        using var db = database.Open();
        return PlanQueries.ArchiveAfterDays(db);
    }

    public void SetArchiveAfterDays(int days)
    {
        if (days is < 0 or > PlanArchive.MaxDays) throw Invalid($"days must be between 0 and {PlanArchive.MaxDays}.");
        database.Write(db =>
        {
            var row = db.Meta.SingleOrDefault(m => m.Key == PlanstashDbContext.ArchiveDays);
            if (row is null) db.Meta.Add(new MetaEntity { Key = PlanstashDbContext.ArchiveDays, Value = days });
            else row.Value = days;
            db.SaveChanges();
            db.Touch();
            return days;
        });
    }

    public IReadOnlyList<PlanSummary> AllPlans()
    {
        using var db = database.Open();
        return Ordered(PlanQueries.Summaries(db, PlanQueries.Visible(db)));
    }

    public PlanDetail GetPlan(string id)
    {
        var key = PlanId.Parse(id);
        using var db = database.Open();
        var plan = PlanQueries.Find(db, key);
        var body = plan.Source == PlanSource.File
            ? SafePath.TryRead(RepositoryPath(db, plan), plan.Path!)
            : db.Plans.Where(p => p.Id == key).Select(p => p.Markdown).Single();
        var history = db.Events.Where(e => e.PlanId == key).OrderByDescending(e => e.Id).Take(20)
            .Select(e => new PlanEvent(e.At, e.FromStatus, e.ToStatus, e.Actor, e.Note))
            .ToList();
        var stored = db.Plans.Where(p => p.Id == key).Select(p => p.VerifyCommand).Single();
        return new(plan, body, history, AccessLog.Read(db, key), ClaimStore.Notes(db, key, 5),
            ClaimStore.Notes(db, key, 1, NoteKind.Handoff).FirstOrDefault(),
            Relations.DependenciesOf(db, key), Relations.DependentsOf(db, key), QuestionStore.ForPlan(db, key),
            VerifyStore.Describe(db, key, VerifyStore.Command(plan.Source, stored, body)));
    }

    public PlanChanges? ChangesSinceRead(string id, string? actor = null)
    {
        var key = PlanId.Parse(id);
        using var db = database.Open();
        var plan = PlanQueries.Find(db, key);
        var body = plan.Source == PlanSource.File
            ? SafePath.TryRead(RepositoryPath(db, plan), plan.Path!)
            : db.Plans.Where(p => p.Id == key).Select(p => p.Markdown).Single();
        if (body is null) return null;

        var versions = db.Versions.Where(v => v.PlanId == key).OrderByDescending(v => v.Id)
            .Select(v => new { v.At, v.Text })
            .ToList();
        var read = db.Accesses.Where(a => a.PlanId == key && (actor == null || a.Actor == actor))
            .OrderByDescending(a => a.Id).Select(a => a.At).FirstOrDefault();
        if (read is null)
        {
            foreach (var version in versions)
                if (LineDiff.Compare(version.Text, body) is { Count: > 0 } changed)
                    return new(ChangeBase.PreviousVersion, version.At, changed);
            return null;
        }

        var seen = versions.FirstOrDefault(v => string.CompareOrdinal(v.At, read) <= 0);
        var from = seen ?? versions.LastOrDefault();
        if (from is null || LineDiff.Compare(from.Text, body) is not { Count: > 0 } lines) return null;
        return seen is null ? new(ChangeBase.OldestKept, from.At, lines) : new(ChangeBase.AgentRead, read, lines);
    }

    public IReadOnlyList<PlanSummary> RelinkCandidates(string id)
    {
        var key = PlanId.Parse(id);
        using var db = database.Open();
        var lost = PlanQueries.Find(db, key);
        if (lost.Source != PlanSource.File || lost.Availability != Availability.Missing) return [];
        return PlanQueries.Summaries(db, Untouched(db)
            .Where(p => p.RepoId == lost.RepoId && p.Id != key)
            .OrderByDescending(p => p.Id));
    }

    public PlanSummary Relink(string id, string foundId, string actor = "user")
    {
        var key = PlanId.Parse(id);
        var foundKey = PlanId.Parse(foundId);
        return database.Write(db =>
        {
            var lost = PlanQueries.Find(db, key);
            if (lost.Source != PlanSource.File || lost.Availability != Availability.Missing)
                throw Invalid($"{id} is not a plan with a missing file.");
            var found = Untouched(db).FirstOrDefault(p => p.Id == foundKey && p.RepoId == lost.RepoId && p.Id != key)
                ?? throw Invalid($"{foundId} is not an untouched file of the same repository.");

            var plan = db.Plans.Single(p => p.Id == key);
            var before = lost.Status;
            // Reads of the file under its new record still happened.
            db.Accesses.Where(a => a.PlanId == foundKey).ExecuteUpdate(s => s.SetProperty(a => a.PlanId, key));
            db.Events.Where(e => e.PlanId == foundKey).ExecuteDelete();
            db.VerifyRuns.Where(r => r.PlanId == foundKey).ExecuteUpdate(s => s.SetProperty(r => r.PlanId, key));
            db.Versions.Where(v => v.PlanId == foundKey).ExecuteUpdate(s => s.SetProperty(v => v.PlanId, key));
            VersionStore.Trim(db, key);
            db.Plans.Where(p => p.Id == foundKey).ExecuteDelete();

            (plan.RelPath, plan.ContentHash, plan.Size, plan.Mtime) = (found.RelPath, found.ContentHash, found.Size, found.Mtime);
            (plan.Title, plan.FileStatus) = (found.Title, found.FileStatus);
            (plan.TasksDone, plan.TasksTotal) = (found.TasksDone, found.TasksTotal);
            plan.Availability = Availability.Ok;
            plan.UpdatedAt = ContextExtensions.Now();
            if (plan.LocalStatus is not null && found.FileStatus is not null && found.FileStatus != plan.LocalSnapshot)
                (plan.LocalStatus, plan.LocalSnapshot) = (null, null);
            var after = plan.LocalStatus ?? plan.FileStatus ?? PlanStatus.Unknown;
            if (before != after) db.AddEvent(key, before, after, "file", null);
            plan.Revision++;
            ClaimStore.AddNote(db, key, actor, null, NoteKind.Change, $"Linked to {plan.RelPath}.", null, null);
            db.SaveChanges();
            db.Touch();
            return PlanQueries.Find(db, key);
        });
    }

    // Found by a scan and never worked with: dropping such a record loses nothing a person or agent did.
    private static IQueryable<PlanEntity> Untouched(PlanstashDbContext db) =>
        PlanQueries.Visible(db).AsNoTracking().Where(p => p.Source == PlanSource.File && p.Availability == Availability.Ok
            && p.LocalStatus == null && p.GroupId == null && p.Priority == PlanPriority.Normal && !p.Tags.Any()
            && p.Claim == null && !p.Notes.Any() && !db.ClaimLog.Any(c => c.PlanId == p.Id) && !db.Questions.Any(q => q.PlanId == p.Id)
            && !db.Links.Any(l => l.PlanId == p.Id || l.DependsOnId == p.Id));

    public PlanSummary SavePlan(string title, string markdown, long? repoId = null, string? requestId = null, string actor = "user") =>
        Save(title, markdown, repoId, requestId, actor, checkSimilar: false, rejectSimilar: false).Plan;

    public PlanSaveResult SavePlanWithSimilar(
        string title, string markdown, long? repoId, string? requestId, string actor, bool rejectSimilar) =>
        Save(title, markdown, repoId, requestId, actor, checkSimilar: true, rejectSimilar);

    public IReadOnlyList<SimilarPlan> FindSimilar(string title, string markdown, long? repoId = null)
    {
        using var db = database.Open();
        CatalogRules.RequireInitialized(db);
        return Similar(db, title, markdown, repoId);
    }

    private PlanSaveResult Save(
        string title, string markdown, long? repoId, string? requestId, string actor, bool checkSimilar, bool rejectSimilar)
    {
        if (string.IsNullOrWhiteSpace(title)) throw Invalid("title is required.");
        if (Encoding.UTF8.GetByteCount(markdown) > ScanLimits.MaxFileBytes) throw Invalid("markdown is larger than 2 MiB.");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{title.Length}:{title}{repoId}:{markdown}")));

        return database.Write(db =>
        {
            db.Scope.Require(ProfileAccess.Work);
            if (repoId is null && !db.Scope.Allows(null))
                throw new PlanstashException("forbidden",
                    "This profile does not allow plans without a repository. Pass repo_id.");
            if (requestId is not null)
            {
                var previous = db.Plans.Where(p => p.RequestId == requestId).Select(p => new { p.Id, p.RequestHash }).FirstOrDefault();
                if (previous is not null)
                    return previous.RequestHash == hash
                        ? new PlanSaveResult(PlanQueries.Find(db, previous.Id), [])
                        : throw new PlanstashException("conflict", "request_id was already used with different content. Use a new request_id.");
            }
            if (repoId is not null && (!db.Scope.Allows(repoId) || !db.Repos.Any(r => r.Id == repoId)))
                throw new PlanstashException("not_found", $"No repository with id {repoId}. Call list_repositories.");

            var similar = checkSimilar ? Similar(db, title, markdown, repoId) : [];
            if (rejectSimilar && similar.Count > 0)
                throw new PlanstashException("duplicate_suspected",
                    "Open plans look like this one. Update one of them with update_plan or add_plan_note, or save again with if_similar set to save.",
                    similar: similar);

            var counted = PlanDocument.Parse(markdown, title);
            var plan = new PlanEntity
            {
                RepoId = repoId,
                Source = PlanSource.App,
                Title = title.Trim(),
                Markdown = markdown,
                LocalStatus = PlanStatus.Open,
                UpdatedAt = ContextExtensions.Now(),
                RequestId = requestId,
                RequestHash = hash,
                TasksDone = counted.TasksDone,
                TasksTotal = counted.TasksTotal,
            };
            db.Plans.Add(plan);
            db.SaveChanges();
            db.AddEvent(plan.Id, null, PlanStatus.Open, actor, null);
            VersionStore.Record(db, plan.Id, markdown);
            db.SaveChanges();
            db.Touch();
            return new PlanSaveResult(PlanQueries.Find(db, plan.Id), similar);
        });
    }

    // Open plans of the repository (or of all when there is none), scored against title and text. A file plan's
    // text is read from its file; one that cannot be read is compared by title alone.
    private static List<SimilarPlan> Similar(PlanstashDbContext db, string title, string markdown, long? repoId)
    {
        var subject = TextSimilarity.Shingles($"{title}\n{markdown}");
        var rows = PlanQueries.Visible(db)
            .Where(p => p.Availability == Availability.Ok && (repoId == null || p.RepoId == repoId))
            .Select(p => new
            {
                p.Id,
                p.Title,
                Status = p.LocalStatus ?? p.FileStatus,
                p.Markdown,
                Repo = p.Repo != null ? p.Repo.Path : null,
                p.RelPath,
            })
            .ToList();
        return rows
            .Where(r => (r.Status ?? PlanStatus.Unknown) is not (PlanStatus.Closed or PlanStatus.Cancelled))
            .Select(r =>
            {
                // A file plan's text already has its heading; a plan saved in the app keeps the title apart.
                var text = r.Markdown is not null ? $"{r.Title}\n{r.Markdown}"
                    : r.Repo is not null && r.RelPath is not null ? SafePath.TryRead(r.Repo, r.RelPath) ?? r.Title
                    : r.Title;
                var score = TextSimilarity.Jaccard(subject, TextSimilarity.Shingles(text));
                return new SimilarPlan(PlanId.Format(r.Id), r.Title, r.Status ?? PlanStatus.Unknown, score);
            })
            .Where(s => s.Score >= TextSimilarity.Threshold)
            .OrderByDescending(s => s.Score)
            .ThenBy(s => PlanId.Parse(s.Id))
            .Take(3)
            .Select(s => s with { Score = Math.Round(s.Score, 2) })
            .ToList();
    }

    public PlanSummary UpdatePlan(
        string id, string markdown, long expectedRevision, string? title = null, string actor = "user", string? claimToken = null)
    {
        var key = PlanId.Parse(id);
        if (title is not null && string.IsNullOrWhiteSpace(title)) throw Invalid("title cannot be empty.");
        if (Encoding.UTF8.GetByteCount(markdown) > ScanLimits.MaxFileBytes) throw Invalid("markdown is larger than 2 MiB.");

        return database.Write(db =>
        {
            var plan = PlanQueries.Find(db, key);
            db.Scope.Require(ProfileAccess.Work);
            if (plan.Source != PlanSource.App) throw Invalid($"{id} is a file plan. Edit {plan.Path} instead.");
            ClaimStore.RequireOwnership(db, key, claimToken, actor);
            var entity = db.Plans.Single(p => p.Id == key);
            var next = title?.Trim() ?? entity.Title;
            if (entity.Markdown == markdown && entity.Title == next) return plan;
            if (plan.Revision != expectedRevision)
                throw new PlanstashException("conflict", "The plan changed since it was read. Call get_plan and decide again.",
                    retryable: true, currentRevision: plan.Revision);

            var counted = PlanDocument.Parse(markdown, next);
            // A plan saved before versions were kept still has its old text to compare with.
            VersionStore.Record(db, key, entity.Markdown!);
            VersionStore.Record(db, key, markdown);
            (entity.Title, entity.Markdown) = (next, markdown);
            (entity.TasksDone, entity.TasksTotal) = (counted.TasksDone, counted.TasksTotal);
            entity.Revision++;
            entity.UpdatedAt = ContextExtensions.Now();
            ClaimStore.AddNote(db, key, actor, null, NoteKind.Change, "Text updated.", null, null);
            db.SaveChanges();
            db.Touch();
            return PlanQueries.Find(db, key);
        });
    }

    public PlanSummary SetStatus(
        string id, string status, long expectedRevision, string? note = null, string actor = "user", string? claimToken = null)
    {
        if (!PlanStatus.Settable.Contains(status))
            throw Invalid($"status must be one of: {string.Join(", ", PlanStatus.Settable)}.");
        var key = PlanId.Parse(id);

        return database.Write(db =>
        {
            var plan = PlanQueries.Find(db, key);
            db.Scope.Require(ProfileAccess.Manage);
            if (plan.Status == status) return plan;
            ClaimStore.RequireOwnership(db, key, claimToken, actor);
            if (plan.Revision != expectedRevision)
                throw new PlanstashException("conflict", "The plan changed since it was read. Call get_plan and decide again.",
                    retryable: true, currentRevision: plan.Revision);

            var entity = db.Plans.Single(p => p.Id == key);
            entity.LocalStatus = status;
            entity.LocalSnapshot = entity.FileStatus;
            entity.Revision++;
            entity.UpdatedAt = ContextExtensions.Now();
            db.AddEvent(key, plan.Status, status, actor, note);
            db.SaveChanges();
            if (status != PlanStatus.InProgress) ClaimStore.Release(db, key);
            db.Touch();
            return PlanQueries.Find(db, key);
        });
    }

    public PlanSummary UseSourceStatus(string id, string actor = "user")
    {
        var key = PlanId.Parse(id);
        return database.Write(db =>
        {
            var plan = PlanQueries.Find(db, key);
            if (plan.Source != PlanSource.File) throw Invalid("Only file plans have a source status.");
            var next = plan.SourceStatus ?? PlanStatus.Unknown;
            var entity = db.Plans.Single(p => p.Id == key);
            if (entity.LocalStatus is null) return plan;

            entity.LocalStatus = null;
            entity.LocalSnapshot = null;
            entity.Revision++;
            entity.UpdatedAt = ContextExtensions.Now();
            if (plan.Status != next) db.AddEvent(key, plan.Status, next, actor, null);
            db.SaveChanges();
            db.Touch();
            return PlanQueries.Find(db, key);
        });
    }

    public void DeletePlan(string id)
    {
        var key = PlanId.Parse(id);
        database.Write(db =>
        {
            var plan = PlanQueries.Find(db, key);
            db.Scope.Require(ProfileAccess.Manage);
            if (!plan.CanDelete) throw Invalid($"{id} comes from {plan.Path}. Delete that file, or leave it out with the scan rules.");
            if (plan.Claim is { IsStale: false } claim) throw ClaimStore.Claimed(claim.Actor, claim.SessionLabel, claim.ExpiresAt);

            foreach (var waiting in db.Links.Where(l => l.DependsOnId == key).Select(l => l.PlanId).ToList())
                ClaimStore.AddNote(db, waiting, "user", null, NoteKind.Change,
                    $"No longer waits for {PlanId.Format(key)} ({plan.Title}), which was deleted.", null, null);
            db.SaveChanges();
            db.Links.Where(l => l.PlanId == key || l.DependsOnId == key).ExecuteDelete();
            ClaimStore.Release(db, key);
            db.ClaimLog.Where(c => c.PlanId == key).ExecuteDelete();
            db.Notes.Where(n => n.PlanId == key).ExecuteDelete();
            db.Questions.Where(q => q.PlanId == key).ExecuteDelete();
            db.Tags.Where(t => t.PlanId == key).ExecuteDelete();
            db.VerifyRuns.Where(r => r.PlanId == key).ExecuteDelete();
            db.Versions.Where(v => v.PlanId == key).ExecuteDelete();
            db.Accesses.Where(a => a.PlanId == key).ExecuteDelete();
            db.Events.Where(e => e.PlanId == key).ExecuteDelete();
            db.Plans.Where(p => p.Id == key).ExecuteDelete();
            db.Touch();
            return key;
        });
        _bodies.TryRemove(key, out _);
    }

    public string? SourceFile(string id)
    {
        using var db = database.Open();
        var plan = PlanQueries.Find(db, PlanId.Parse(id));
        if (plan.Source != PlanSource.File) return null;
        var repo = RepositoryPath(db, plan);
        return SafePath.TryRead(repo, plan.Path!) is null ? null : Path.GetFullPath(Path.Combine(repo, plan.Path!));
    }

    private static string RepositoryPath(PlanstashDbContext db, PlanSummary plan) =>
        db.Repos.AsNoTracking().Single(r => r.Id == plan.RepoId).Path;

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
