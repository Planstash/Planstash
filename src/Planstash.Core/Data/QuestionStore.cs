using Microsoft.EntityFrameworkCore;
using Planstash.Core.Data.Entities;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

/// <summary>Questions of a plan. A plan waits for the user while one of them is open.</summary>
internal static class QuestionStore
{
    /// <summary>How many answered questions stay in a plan's detail.</summary>
    public const int RecentAnswers = 5;

    /// <summary>Open questions first, oldest first, then the most recently answered ones.</summary>
    public static IReadOnlyList<PlanQuestion> ForPlan(PlanstashDbContext db, long plan)
    {
        var open = db.Questions.AsNoTracking().Where(q => q.PlanId == plan && q.AnsweredAt == null)
            .OrderBy(q => q.Id).ToList();
        var answered = db.Questions.AsNoTracking().Where(q => q.PlanId == plan && q.AnsweredAt != null)
            .OrderByDescending(q => q.Id).Take(RecentAnswers).ToList();
        return open.Concat(answered).Select(Map).ToList();
    }

    public static PlanQuestion Map(QuestionEntity q) =>
        new(q.Id, q.At, q.Actor, q.Text, q.AnsweredAt, q.AnsweredBy, q.Answer);
}
