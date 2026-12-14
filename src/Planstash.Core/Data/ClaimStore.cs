using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Planstash.Core.Data.Entities;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

/// <summary>Claim and note rows, shared by the services that must respect them.</summary>
internal static class ClaimStore
{
    /// <summary>Agents are held to claims; the user at the desktop or command line always may act.</summary>
    public static void RequireOwnership(PlanstashDbContext db, long plan, string? token, string actor)
    {
        if (!actor.StartsWith("mcp:", StringComparison.Ordinal)) return;
        var claim = db.Claims.AsNoTracking().FirstOrDefault(k => k.PlanId == plan);
        if (claim is not null && claim.Token != token && !IsExpired(claim.ExpiresAt))
            throw Claimed(claim.Actor, claim.SessionLabel, claim.ExpiresAt);
    }

    public static PlanstashException Claimed(string actor, string label, string expiresAt) =>
        new("claimed",
            $"Another session is working on this plan: {label} ({actor}), until {expiresAt}. " +
            "Tell the user. Take it over only if the user asks.");

    public static bool IsExpired(string expiresAt) => string.CompareOrdinal(expiresAt, ContextExtensions.Now()) < 0;

    private static readonly TimeSpan QuietAfter = TimeSpan.FromDays(2);

    /// <summary>Counted from the claim when the last commit is older, so taking up an old branch is not marked.</summary>
    public static bool IsQuiet(DateTimeOffset lastCommit, string claimedAt, DateTimeOffset now)
    {
        var claimed = DateTimeOffset.Parse(claimedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        return now - (lastCommit > claimed ? lastCommit : claimed) >= QuietAfter;
    }

    public static void Release(PlanstashDbContext db, long plan) => db.Claims.Where(k => k.PlanId == plan).ExecuteDelete();

    public static PlanNote AddNote(
        PlanstashDbContext db, long plan, string actor, string? label, string kind, string body, string? branch, string? headCommit)
    {
        var note = new PlanNote(ContextExtensions.Now(), actor, label, kind, body, branch, headCommit);
        db.Notes.Add(new NoteEntity
        {
            PlanId = plan,
            At = note.At,
            Actor = actor,
            SessionLabel = label,
            Kind = kind,
            Body = body,
            Branch = branch,
            HeadCommit = headCommit,
        });
        return note;
    }

    public static List<PlanNote> Notes(PlanstashDbContext db, long plan, int limit, string? kind = null) =>
        db.Notes.Where(n => n.PlanId == plan && (kind == null || n.Kind == kind))
            .OrderByDescending(n => n.Id)
            .Take(limit)
            .Select(n => new PlanNote(n.At, n.Actor, n.SessionLabel, n.Kind, n.Body, n.Branch, n.HeadCommit))
            .ToList();
}
