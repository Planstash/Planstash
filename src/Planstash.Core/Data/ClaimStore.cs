using Microsoft.Data.Sqlite;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

/// <summary>Claim and note rows, shared by the services that must respect them.</summary>
internal static class ClaimStore
{
    /// <summary>Agents are held to claims; the user at the desktop or command line always may act.</summary>
    public static void RequireOwnership(SqliteConnection c, SqliteTransaction tx, long plan, string? token, string actor)
    {
        if (!actor.StartsWith("mcp:", StringComparison.Ordinal)) return;
        var holder = c.Query("SELECT token, actor, session_label, expires_at FROM plan_claims WHERE plan_id = $p",
            r => (Token: r.GetString(0), Actor: r.GetString(1), Label: r.GetString(2), ExpiresAt: r.GetString(3)), tx, ("$p", plan));
        if (holder is [var claim] && claim.Token != token && !IsExpired(claim.ExpiresAt))
            throw Claimed(claim.Actor, claim.Label, claim.ExpiresAt);
    }

    public static PlanstashException Claimed(string actor, string label, string expiresAt) =>
        new("claimed",
            $"Another session is working on this plan: {label} ({actor}), until {expiresAt}. " +
            "Tell the user. Take it over only if the user asks.");

    public static bool IsExpired(string expiresAt) => string.CompareOrdinal(expiresAt, SqlExtensions.Now()) < 0;

    public static void Release(SqliteConnection c, SqliteTransaction tx, long plan) =>
        c.Execute("DELETE FROM plan_claims WHERE plan_id = $p", tx, ("$p", plan));

    public static PlanNote AddNote(
        SqliteConnection c, SqliteTransaction tx, long plan, string actor, string? label, string kind, string body,
        string? branch, string? headCommit)
    {
        var note = new PlanNote(SqlExtensions.Now(), actor, label, kind, body, branch, headCommit);
        c.Execute("""
            INSERT INTO plan_notes (plan_id, at, actor, session_label, kind, body, branch, head_commit)
            VALUES ($p, $at, $actor, $label, $kind, $body, $branch, $head)
            """, tx, ("$p", plan), ("$at", note.At), ("$actor", actor), ("$label", label), ("$kind", kind), ("$body", body),
            ("$branch", branch), ("$head", headCommit));
        return note;
    }

    public static List<PlanNote> Notes(SqliteConnection c, SqliteTransaction? tx, long plan, int limit, string? kind = null) =>
        c.Query("""
            SELECT at, actor, session_label, kind, body, branch, head_commit FROM plan_notes
            WHERE plan_id = $p AND ($kind IS NULL OR kind = $kind) ORDER BY id DESC LIMIT $limit
            """,
            r => new PlanNote(r.GetString(0), r.GetString(1), r.Text(2), r.GetString(3), r.GetString(4), r.Text(5), r.Text(6)),
            tx, ("$p", plan), ("$kind", kind), ("$limit", limit));
}
