using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Data.Entities;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class QuestionService(CatalogDatabase database) : IQuestionService
{
    private const int MaxTextLength = 4000;

    public PlanQuestion Ask(string id, string question, string? claimToken = null, string actor = "user")
    {
        var key = PlanId.Parse(id);
        var text = RequireText(question, "A question is required.");

        return database.Write(db =>
        {
            var plan = PlanQueries.Find(db, key);
            db.Scope.Require(ProfileAccess.Work);
            if (plan.Status is PlanStatus.Closed or PlanStatus.Cancelled)
                throw new PlanstashException("invalid_input", $"{id} is {plan.Status}. Set it to open first if the work resumes.");
            ClaimStore.RequireOwnership(db, key, claimToken, actor);
            var entity = new QuestionEntity { PlanId = key, At = ContextExtensions.Now(), Actor = actor, Text = text };
            db.Questions.Add(entity);
            db.SaveChanges();
            db.Touch();
            return QuestionStore.Map(entity);
        });
    }

    public PlanQuestion Answer(string id, string answer, long? questionId = null, string actor = "user")
    {
        var key = PlanId.Parse(id);
        var text = RequireText(answer, "An answer is required.");

        return database.Write(db =>
        {
            PlanQueries.Find(db, key);
            db.Scope.Require(ProfileAccess.Work);
            var open = db.Questions.Where(q => q.PlanId == key && q.AnsweredAt == null);
            var entity = (questionId is null ? open.OrderBy(q => q.Id) : open.Where(q => q.Id == questionId)).FirstOrDefault()
                ?? throw new PlanstashException("not_found", questionId is null
                    ? $"{id} has no open question."
                    : $"{id} has no open question {questionId}.");
            (entity.AnsweredAt, entity.AnsweredBy, entity.Answer) = (ContextExtensions.Now(), actor, text);
            ClaimStore.AddNote(db, key, actor, null, NoteKind.Change, "Answered a question.", null, null);
            db.SaveChanges();
            db.Touch();
            return QuestionStore.Map(entity);
        });
    }

    private static string RequireText(string? text, string missing)
    {
        var trimmed = text?.Trim() ?? "";
        if (trimmed.Length == 0) throw new PlanstashException("invalid_input", missing);
        if (trimmed.Length > MaxTextLength) throw new PlanstashException("invalid_input", $"Text is at most {MaxTextLength} characters.");
        return trimmed;
    }
}
