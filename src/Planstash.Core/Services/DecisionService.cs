using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class DecisionService(CatalogDatabase database) : IDecisionService
{
    public DecisionPage ListDecisions(
        long? repoId = null,
        string? query = null,
        DecisionFilter filter = DecisionFilter.Active,
        int limit = 25,
        string? cursor = null)
    {
        if (limit is < 1 or > 100) throw Invalid("limit must be between 1 and 100.");
        var after = cursor is null ? long.MaxValue : ParseCursor(cursor);

        using var db = database.Open();
        CatalogRules.RequireInitialized(db);
        var plans = PlanQueries.Visible(db).Where(p => repoId == null || p.RepoId == repoId).Select(p => p.Id);
        var notes = db.Notes.Where(n => n.Kind == NoteKind.Decision && plans.Contains(n.PlanId));
        notes = filter switch
        {
            DecisionFilter.Active => notes.Where(n => n.SupersededAt == null),
            DecisionFilter.Superseded => notes.Where(n => n.SupersededAt != null),
            _ => notes,
        };
        var rows = notes.OrderByDescending(n => n.Id)
            .Select(n => new
            {
                n.Id,
                n.PlanId,
                Title = n.Plan.Title,
                RepoId = n.Plan.RepoId,
                Repo = n.Plan.Repo != null ? n.Plan.Repo.Name : null,
                n.At,
                n.Actor,
                n.SessionLabel,
                n.Body,
                n.SupersededAt,
            })
            .ToList();

        var matching = rows
            .Where(r => CatalogRules.Matches(query, r.Title, r.Body, r.Repo, PlanId.Format(r.PlanId)))
            .ToList();
        var page = matching.Where(r => r.Id < after).Take(limit)
            .Select(r => new DecisionNote(r.Id, PlanId.Format(r.PlanId), r.Title, r.RepoId, r.Repo, r.At, r.Actor,
                r.SessionLabel, r.Body, r.SupersededAt))
            .ToList();
        var more = matching.Count(r => r.Id < after) > page.Count;
        return new(page, matching.Count, more ? page[^1].NoteId.ToString(CultureInfo.InvariantCulture) : null);
    }

    public void SetSuperseded(long noteId, bool superseded)
    {
        database.Write(db =>
        {
            var plans = PlanQueries.Visible(db).Select(p => p.Id);
            var note = db.Notes.SingleOrDefault(n => n.Id == noteId && n.Kind == NoteKind.Decision && plans.Contains(n.PlanId))
                ?? throw new PlanstashException("not_found", $"No decision with id {noteId}.");
            note.SupersededAt = superseded ? ContextExtensions.Now() : null;
            db.SaveChanges();
            db.Touch();
            return 0;
        });
    }

    private static long ParseCursor(string cursor) =>
        long.TryParse(cursor, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : throw Invalid("cursor is not one that list_decisions returned.");

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
