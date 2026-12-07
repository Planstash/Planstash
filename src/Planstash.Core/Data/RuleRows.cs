using Planstash.Core.Models;

namespace Planstash.Core.Data;

internal static class RuleRows
{
    public const string Include = "include";
    public const string Exclude = "exclude";
    public const string Skip = "skip";
    public const string Track = "track";

    /// <summary>The rules of every repository that has any.</summary>
    public static Dictionary<string, RepoRules> Load(PlanstashDbContext db) =>
        db.RepoRules.OrderBy(r => r.Pattern)
            .Select(r => new { r.RepoPath, r.Kind, r.Pattern })
            .AsEnumerable()
            .GroupBy(r => r.RepoPath, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => new RepoRules(
                g.Where(x => x.Kind == Include).Select(x => x.Pattern).ToList(),
                g.Where(x => x.Kind == Exclude).Select(x => x.Pattern).ToList(),
                g.Any(x => x.Kind == Skip),
                g.Any(x => x.Kind == Track)), StringComparer.Ordinal);
}
