using Planstash.Core.Models;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>The warning and the candidate lines shown before a plan that resembles open ones is saved.</summary>
public static class SimilarPlanText
{
    public static string Describe(IReadOnlyList<SimilarPlan> similar)
    {
        var lines = similar.Select(s => Localizer.Format(Strings.SimilarLine, s.Id, s.Title, s.Status, (int)Math.Round(s.Score * 100)))
            .Prepend(Strings.SimilarWarning);
        return string.Join('\n', lines);
    }
}
