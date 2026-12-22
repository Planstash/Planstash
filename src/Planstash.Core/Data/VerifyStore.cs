using Microsoft.EntityFrameworkCore;
using Planstash.Core.Documents;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

/// <summary>The verify command of a plan and its last run.</summary>
internal static class VerifyStore
{
    /// <summary>The end of the output that is kept with a run.</summary>
    public const int TailChars = 2000;

    /// <summary>A file plan declares its command in the file; a plan saved in Planstash may store one.</summary>
    public static string? Command(string source, string? stored, string? body)
    {
        var declared = body is null ? null : PlanDocument.Parse(body, "").Verify;
        return source == PlanSource.File ? declared : stored ?? declared;
    }

    public static PlanVerify Describe(PlanstashDbContext db, long planId, string? command)
    {
        var last = db.VerifyRuns.Where(r => r.PlanId == planId).OrderByDescending(r => r.Id)
            .Select(r => new VerifyRun(r.At, r.Command, r.Passed, r.ExitCode, r.DurationMs, r.OutputTail, r.Actor))
            .FirstOrDefault();
        // Each text change is kept as a version, so the newest one says when the plan last changed.
        var changed = db.Versions.Where(v => v.PlanId == planId).Max(v => (string?)v.At);
        var stale = last is not null && command is not null
            && (last.Command != command || (changed is not null && string.CompareOrdinal(last.At, changed) < 0));
        return new(command, last, stale);
    }
}
