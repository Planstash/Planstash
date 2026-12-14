using Planstash.Core.Models;
using Planstash.Desktop.Formatting;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed record QuestionRow(PlanQuestion Question)
{
    public string Text => Question.Text;
    public string? Answer => Question.Answer;
    public bool HasAnswer => Question.Answer is not null;

    public string Meta => Question.AnsweredAt is null
        ? Localizer.Format(Strings.QuestionAsked, HistoryFormatter.Actor(Question.Actor), HistoryFormatter.Date(Question.At))
        : Localizer.Format(Strings.QuestionAnswered, HistoryFormatter.Actor(Question.AnsweredBy ?? "user"),
            HistoryFormatter.Date(Question.AnsweredAt));
}
