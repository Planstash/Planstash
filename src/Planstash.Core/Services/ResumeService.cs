using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class ResumeService(CatalogDatabase database, ICommitService commits) : IResumeService
{
    private const int WorkLimit = 5;
    private const int DependencyLimit = 5;
    private const int LineLimit = 60;
    private const int TextLimit = 600;

    public ResumePack Build(PlanDetail detail, PlanChanges? changes)
    {
        var (work, workCut) = RecentWork(PlanId.Parse(detail.Plan.Id));
        var git = Git(detail);
        var (dependencies, dependenciesCut) = Handoffs(detail.Dependencies);
        var (diff, diffCut) = Diff(changes);
        var gitCut = git is { CommitsTruncated: true } or { FilesTruncated: true };
        return new(work, git, dependencies, diff, workCut || gitCut || dependenciesCut || diffCut);
    }

    // Progress and decision notes only: the handoff is already shown in full by the plan itself.
    private (IReadOnlyList<PlanNote> Notes, bool Cut) RecentWork(long plan)
    {
        using var db = database.Open();
        var rows = db.Notes.Where(n => n.PlanId == plan && (n.Kind == NoteKind.Progress || n.Kind == NoteKind.Decision))
            .OrderByDescending(n => n.Id)
            .Take(WorkLimit + 1)
            .Select(n => new PlanNote(n.At, n.Actor, n.SessionLabel, n.Kind, n.Body, n.Branch, n.HeadCommit))
            .ToList();
        var shown = rows.Take(WorkLimit).Select(n => n with { Body = Shorten(n.Body) }).ToList();
        return (shown, rows.Count > WorkLimit || rows.Take(WorkLimit).Any(n => IsLong(n.Body)));
    }

    // Git answers for the claim while one is held; after a release, for the branch the last handoff named.
    private ClaimGit? Git(PlanDetail detail)
    {
        var plan = detail.Plan;
        if (plan.Claim is { } claim) return commits.Work(plan, claim.Branch, claim.Worktree, ClaimedSince(claim.ClaimedAt));
        return detail.LastHandoff?.Branch is { } branch ? commits.Work(plan, branch, null, null) : null;
    }

    // Git dates commits to the second, so a commit made just after the claim must not look older than it.
    private static DateTimeOffset? ClaimedSince(string claimedAt) =>
        DateTimeOffset.TryParse(claimedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
            ? at - TimeSpan.FromTicks(at.Ticks % TimeSpan.TicksPerSecond)
            : null;

    private static (IReadOnlyList<RelatedPlan> Plans, bool Cut) Handoffs(IReadOnlyList<RelatedPlan> dependencies)
    {
        var waiting = dependencies.Where(d => d.LastHandoff is not null).ToList();
        var shown = waiting.Take(DependencyLimit)
            .Select(d => d with
            {
                ClosingNote = d.ClosingNote is null ? null : Shorten(d.ClosingNote),
                LastHandoff = d.LastHandoff is { } handoff ? handoff with { Body = Shorten(handoff.Body) } : null,
            })
            .ToList();
        var cut = waiting.Count > DependencyLimit || waiting.Take(DependencyLimit).Any(d =>
            IsLong(d.LastHandoff!.Body) || (d.ClosingNote is not null && IsLong(d.ClosingNote)));
        return (shown, cut);
    }

    private static (PlanChanges? Changes, bool Cut) Diff(PlanChanges? changes) =>
        changes is { Lines.Count: > LineLimit }
            ? (changes with { Lines = changes.Lines.Take(LineLimit).ToList() }, true)
            : (changes, false);

    private static bool IsLong(string text) => text.Length > TextLimit;

    private static string Shorten(string text) => IsLong(text) ? text[..TextLimit] + "…" : text;
}
