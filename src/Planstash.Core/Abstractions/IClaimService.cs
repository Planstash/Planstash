using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>
/// Claims and handoff notes, so that one agent can continue where another stopped. A claim is advisory:
/// it guards Planstash's own writes, not the files an agent edits.
/// </summary>
public interface IClaimService
{
    /// <summary>
    /// Takes a plan, or renews a claim when the token matches. A live claim of another session is only
    /// replaced with <see cref="ClaimRequest.Takeover"/>; an expired one is replaced freely. A session that lost
    /// its token gets a new one with <see cref="ClaimRequest.Resume"/>, if the claim was made by the same client
    /// in the same worktree.
    /// </summary>
    ClaimResult Claim(string id, ClaimRequest request, string actor);

    /// <summary>Adds a note. With the claim's token it also extends the claim.</summary>
    PlanNote AddNote(
        string id, string body, string kind = NoteKind.Handoff, string? claimToken = null,
        string? branch = null, string? headCommit = null, string actor = "user");

    /// <summary>
    /// Ends a claim with a handoff note and, optionally, a new status. A note that looks incomplete is still
    /// accepted; the result then has a <see cref="PlanSummary.Warning"/>.
    /// </summary>
    PlanSummary Release(string id, string claimToken, string note, string? status = null, string actor = "user");

    /// <summary>The user ends whatever claim there is.</summary>
    PlanSummary ForceRelease(string id);

    /// <summary>Newest first.</summary>
    IReadOnlyList<PlanNote> ListNotes(string id, int limit = 20);
}
