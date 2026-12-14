using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>
/// Questions an agent puts to the user while it works on a plan. The plan waits for the user until every
/// question is answered; the answer is then there for the next agent to read.
/// </summary>
public interface IQuestionService
{
    /// <summary>Stores an open question. With another session's live claim, the claim's token is required.</summary>
    PlanQuestion Ask(string id, string question, string? claimToken = null, string actor = "user");

    /// <summary>
    /// Answers an open question: <paramref name="questionId"/>, or the oldest open one when null. The answer
    /// is recorded in the plan's history with who answered and when.
    /// </summary>
    PlanQuestion Answer(string id, string answer, long? questionId = null, string actor = "user");
}
