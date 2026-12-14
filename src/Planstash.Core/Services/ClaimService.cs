using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Data.Entities;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed partial class ClaimService(CatalogDatabase database) : IClaimService
{
    private const int MaxNoteLength = 4000;
    private const int MaxLabelLength = 120;
    private const int MinHandoffLength = 80;
    // Done, stopped, next.
    private const int MinHandoffParts = 3;

    public ClaimResult Claim(string id, ClaimRequest request, string actor)
    {
        var key = PlanId.Parse(id);
        var label = request.SessionLabel?.Trim() ?? "";
        if (label.Length is 0 or > MaxLabelLength) throw Invalid($"session_label is required, at most {MaxLabelLength} characters.");
        var ttl = Math.Clamp(request.TtlMinutes, 5, 480);

        return database.Write(db =>
        {
            var plan = PlanQueries.Find(db, key);
            db.Scope.Require(ProfileAccess.Work);
            if (plan.Status is PlanStatus.Closed or PlanStatus.Cancelled)
                throw Invalid($"{id} is {plan.Status}. Set it to open first if the work resumes.");

            var claim = db.Claims.FirstOrDefault(k => k.PlanId == key);
            var renews = claim is not null && claim.Token == request.Token;
            // Two sessions of one client in one folder would collide anyway, so that pair identifies "me".
            var resumes = claim is not null && !renews && request.Resume && !string.IsNullOrWhiteSpace(request.Worktree)
                && claim.Actor == actor && claim.Worktree == request.Worktree;
            if (claim is not null && !renews && !resumes && !ClaimStore.IsExpired(claim.ExpiresAt))
            {
                if (!request.Takeover) throw ClaimStore.Claimed(claim.Actor, claim.SessionLabel, claim.ExpiresAt);
                ClaimStore.AddNote(db, key, actor, label, NoteKind.Takeover,
                    $"Took over from {claim.SessionLabel} ({claim.Actor}).", request.Branch, request.HeadCommit);
            }

            var token = renews ? claim!.Token : Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
            if (claim is null)
            {
                claim = new ClaimEntity
                {
                    PlanId = key,
                    Token = token,
                    Actor = actor,
                    SessionLabel = label,
                    ClaimedAt = ContextExtensions.Now(),
                    ExpiresAt = Until(ttl),
                };
                db.Claims.Add(claim);
            }
            else if (!renews)
            {
                claim.ClaimedAt = ContextExtensions.Now();
            }
            (claim.Token, claim.Actor, claim.SessionLabel) = (token, actor, label);
            (claim.Branch, claim.Worktree, claim.HeadCommit) = (request.Branch, request.Worktree, request.HeadCommit);
            (claim.ExpiresAt, claim.TtlMinutes) = (Until(ttl), ttl);

            if (!renews)
                db.ClaimLog.Add(new ClaimLogEntity { PlanId = key, At = ContextExtensions.Now(), Actor = actor, SessionLabel = label });
            if (plan.Status != PlanStatus.InProgress) ChangeStatus(db, key, plan.Status, PlanStatus.InProgress, actor);
            db.SaveChanges();
            db.Touch();
            return new ClaimResult(token, PlanQueries.Find(db, key), ClaimStore.Notes(db, key, 1, NoteKind.Handoff).FirstOrDefault());
        });
    }

    public PlanNote AddNote(
        string id, string body, string kind = NoteKind.Handoff, string? claimToken = null,
        string? branch = null, string? headCommit = null, string actor = "user")
    {
        var key = PlanId.Parse(id);
        RequireNote(body);
        if (!NoteKind.Writable.Contains(kind)) throw Invalid($"kind must be one of: {string.Join(", ", NoteKind.Writable)}.");

        return database.Write(db =>
        {
            PlanQueries.Find(db, key);
            db.Scope.Require(ProfileAccess.Work);
            ClaimStore.RequireOwnership(db, key, claimToken, actor);
            var claim = db.Claims.FirstOrDefault(k => k.PlanId == key);
            var owns = claim is not null && claim.Token == claimToken;
            if (owns)
            {
                claim!.ExpiresAt = Until(claim.TtlMinutes);
                claim.Branch = branch ?? claim.Branch;
                claim.HeadCommit = headCommit ?? claim.HeadCommit;
            }
            var note = ClaimStore.AddNote(db, key, actor, owns ? claim!.SessionLabel : null, kind, body.Trim(), branch, headCommit);
            db.SaveChanges();
            db.Touch();
            return note;
        });
    }

    public PlanSummary Release(string id, string claimToken, string note, string? status = null, string actor = "user")
    {
        var key = PlanId.Parse(id);
        RequireNote(note);
        if (status is not null && !PlanStatus.Settable.Contains(status))
            throw Invalid($"status must be one of: {string.Join(", ", PlanStatus.Settable)}.");

        return database.Write(db =>
        {
            var plan = PlanQueries.Find(db, key);
            db.Scope.Require(ProfileAccess.Work);
            if (status is not null && status != plan.Status && status is not (PlanStatus.Closed or PlanStatus.InProgress))
                db.Scope.Require(ProfileAccess.Manage);
            var claim = db.Claims.FirstOrDefault(k => k.PlanId == key);
            if (claim is null || claim.Token != claimToken)
                throw new PlanstashException("claim_lost",
                    "This session no longer holds the plan. Call get_plan; leave a note with add_plan_note if nobody holds it.");

            // The branch and commit stay with the handoff: they are all that remains of the claim once it is released.
            ClaimStore.AddNote(db, key, actor, claim.SessionLabel, NoteKind.Handoff, note.Trim(), claim.Branch, claim.HeadCommit);
            db.Claims.Remove(claim);
            if (status is not null && status != plan.Status) ChangeStatus(db, key, plan.Status, status, actor);
            db.SaveChanges();
            db.Touch();
            return PlanQueries.Find(db, key) with { Warning = HandoffWarning(note) };
        });
    }

    public PlanSummary ForceRelease(string id)
    {
        var key = PlanId.Parse(id);
        return database.Write(db =>
        {
            if (db.Claims.FirstOrDefault(k => k.PlanId == key) is { } claim)
            {
                ClaimStore.AddNote(db, key, "user", null, NoteKind.Takeover,
                    $"Released the claim of {claim.SessionLabel} ({claim.Actor}).", null, null);
                db.Claims.Remove(claim);
                db.SaveChanges();
                db.Touch();
            }
            return PlanQueries.Find(db, key);
        });
    }

    public IReadOnlyList<PlanNote> ListNotes(string id, int limit = 20)
    {
        using var db = database.Open();
        return ClaimStore.Notes(db, PlanId.Parse(id), limit);
    }

    // Same bookkeeping as a status set by hand: a local choice over what the file says.
    private static void ChangeStatus(PlanstashDbContext db, long plan, string from, string to, string actor)
    {
        var entity = db.Plans.Single(p => p.Id == plan);
        entity.LocalStatus = to;
        entity.LocalSnapshot = entity.FileStatus;
        entity.Revision++;
        entity.UpdatedAt = ContextExtensions.Now();
        db.AddEvent(plan, from, to, actor, null);
    }

    // Notes come in any language, so only the shape is checked: long enough, and several sentences or lines.
    private static string? HandoffWarning(string note) =>
        note.Trim().Length >= MinHandoffLength
        && PartBreaks().Split(note).Count(part => part.Any(char.IsLetter)) >= MinHandoffParts
            ? null
            : "The plan is released, but the handoff note looks incomplete. Say what was done, where it stopped and what is next, "
              + "each in its own sentence or line. Add the fuller note with add_plan_note (kind handoff).";

    // A full stop inside a file name or version number does not end a sentence.
    [GeneratedRegex(@"[\r\n]+|[.!?;؟]+(?=\s|$)|[。！？；]+")]
    private static partial Regex PartBreaks();

    private static string Until(int minutes) => DateTime.UtcNow.AddMinutes(minutes).ToString("O");

    private static void RequireNote(string note)
    {
        if (string.IsNullOrWhiteSpace(note)) throw Invalid("A note is required: what was done, where it stopped, what is next.");
        if (note.Length > MaxNoteLength) throw Invalid($"A note is at most {MaxNoteLength} characters.");
    }

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
