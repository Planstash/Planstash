using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class ClaimService(SqliteDatabase db) : IClaimService
{
    private const int MaxNoteLength = 4000;
    private const int MaxLabelLength = 120;

    private sealed record Holder(string Token, string Actor, string Label, string ExpiresAt, int TtlMinutes);

    public ClaimResult Claim(string id, ClaimRequest request, string actor)
    {
        var key = PlanId.Parse(id);
        var label = request.SessionLabel?.Trim() ?? "";
        if (label.Length is 0 or > MaxLabelLength) throw Invalid($"session_label is required, at most {MaxLabelLength} characters.");
        var ttl = Math.Clamp(request.TtlMinutes, 5, 480);

        return db.Write((c, tx) =>
        {
            var plan = PlanQueries.Find(c, tx, key);
            if (plan.Status is PlanStatus.Closed or PlanStatus.Cancelled)
                throw Invalid($"{id} is {plan.Status}. Set it to open first if the work resumes.");

            var holder = Find(c, tx, key);
            var renews = holder is not null && holder.Token == request.Token;
            if (holder is not null && !renews && !ClaimStore.IsExpired(holder.ExpiresAt))
            {
                if (!request.Takeover) throw ClaimStore.Claimed(holder.Actor, holder.Label, holder.ExpiresAt);
                ClaimStore.AddNote(c, tx, key, actor, label, NoteKind.Takeover,
                    $"Took over from {holder.Label} ({holder.Actor}).", request.Branch, request.HeadCommit);
            }

            var token = renews ? holder!.Token : Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
            c.Execute("""
                INSERT INTO plan_claims (plan_id, token, actor, session_label, branch, worktree, head_commit, claimed_at, expires_at, ttl_minutes)
                VALUES ($p, $token, $actor, $label, $branch, $worktree, $head, $now, $until, $ttl)
                ON CONFLICT (plan_id) DO UPDATE SET token = $token, actor = $actor, session_label = $label, branch = $branch,
                    worktree = $worktree, head_commit = $head, expires_at = $until, ttl_minutes = $ttl,
                    claimed_at = CASE WHEN token = $token THEN claimed_at ELSE $now END
                """, tx, ("$p", key), ("$token", token), ("$actor", actor), ("$label", label), ("$branch", request.Branch),
                ("$worktree", request.Worktree), ("$head", request.HeadCommit), ("$now", SqlExtensions.Now()),
                ("$until", Until(ttl)), ("$ttl", ttl));

            if (!renews)
                c.Execute("INSERT INTO claim_log (plan_id, at, actor, session_label) VALUES ($p, $at, $a, $l)", tx,
                    ("$p", key), ("$at", SqlExtensions.Now()), ("$a", actor), ("$l", label));
            if (plan.Status != PlanStatus.InProgress) ChangeStatus(c, tx, key, plan.Status, PlanStatus.InProgress, actor, null);
            c.Touch(tx);
            return new ClaimResult(token, PlanQueries.Find(c, tx, key),
                ClaimStore.Notes(c, tx, key, 1, NoteKind.Handoff).FirstOrDefault());
        });
    }

    public PlanNote AddNote(
        string id, string body, string kind = NoteKind.Handoff, string? claimToken = null,
        string? branch = null, string? headCommit = null, string actor = "user")
    {
        var key = PlanId.Parse(id);
        RequireNote(body);
        if (!NoteKind.Writable.Contains(kind)) throw Invalid($"kind must be one of: {string.Join(", ", NoteKind.Writable)}.");

        return db.Write((c, tx) =>
        {
            PlanQueries.Find(c, tx, key);
            ClaimStore.RequireOwnership(c, tx, key, claimToken, actor);
            var holder = Find(c, tx, key);
            var owns = holder is not null && holder.Token == claimToken;
            if (owns)
                c.Execute("""
                    UPDATE plan_claims SET expires_at = $until, branch = COALESCE($branch, branch),
                        head_commit = COALESCE($head, head_commit) WHERE plan_id = $p
                    """, tx, ("$until", Until(holder!.TtlMinutes)), ("$branch", branch), ("$head", headCommit), ("$p", key));
            var note = ClaimStore.AddNote(c, tx, key, actor, owns ? holder!.Label : null, kind, body.Trim(), branch, headCommit);
            c.Touch(tx);
            return note;
        });
    }

    public PlanSummary Release(string id, string claimToken, string note, string? status = null, string actor = "user")
    {
        var key = PlanId.Parse(id);
        RequireNote(note);
        if (status is not null && !PlanStatus.Settable.Contains(status))
            throw Invalid($"status must be one of: {string.Join(", ", PlanStatus.Settable)}.");

        return db.Write((c, tx) =>
        {
            var plan = PlanQueries.Find(c, tx, key);
            var holder = Find(c, tx, key);
            if (holder is null || holder.Token != claimToken)
                throw new PlanstashException("claim_lost",
                    "This session no longer holds the plan. Call get_plan; leave a note with add_plan_note if nobody holds it.");

            ClaimStore.AddNote(c, tx, key, actor, holder.Label, NoteKind.Handoff, note.Trim(), null, null);
            ClaimStore.Release(c, tx, key);
            if (status is not null && status != plan.Status) ChangeStatus(c, tx, key, plan.Status, status, actor, null);
            c.Touch(tx);
            return PlanQueries.Find(c, tx, key);
        });
    }

    public PlanSummary ForceRelease(string id)
    {
        var key = PlanId.Parse(id);
        return db.Write((c, tx) =>
        {
            if (Find(c, tx, key) is { } holder)
            {
                ClaimStore.AddNote(c, tx, key, "user", null, NoteKind.Takeover,
                    $"Released the claim of {holder.Label} ({holder.Actor}).", null, null);
                ClaimStore.Release(c, tx, key);
                c.Touch(tx);
            }
            return PlanQueries.Find(c, tx, key);
        });
    }

    public IReadOnlyList<PlanNote> ListNotes(string id, int limit = 20)
    {
        using var c = db.Open();
        return ClaimStore.Notes(c, null, PlanId.Parse(id), limit);
    }

    private static Holder? Find(SqliteConnection c, SqliteTransaction tx, long plan) =>
        c.Query("SELECT token, actor, session_label, expires_at, ttl_minutes FROM plan_claims WHERE plan_id = $p",
            r => new Holder(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4)), tx, ("$p", plan))
            .FirstOrDefault();

    // Same bookkeeping as a status set by hand: a local choice over what the file says.
    private static void ChangeStatus(
        SqliteConnection c, SqliteTransaction tx, long plan, string from, string to, string actor, string? note)
    {
        c.Execute("""
            UPDATE plans SET local_status = $status, local_snapshot = file_status, revision = revision + 1, updated_at = $now
            WHERE id = $id
            """, tx, ("$status", to), ("$now", SqlExtensions.Now()), ("$id", plan));
        c.AddEvent(tx, plan, from, to, actor, note);
    }

    private static string Until(int minutes) => DateTime.UtcNow.AddMinutes(minutes).ToString("O");

    private static void RequireNote(string note)
    {
        if (string.IsNullOrWhiteSpace(note)) throw Invalid("A note is required: what was done, where it stopped, what is next.");
        if (note.Length > MaxNoteLength) throw Invalid($"A note is at most {MaxNoteLength} characters.");
    }

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
