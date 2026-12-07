using Microsoft.Data.Sqlite;
using Planstash.Core.Models;

namespace Planstash.Core.Data;

internal static class RuleRows
{
    public const string Include = "include";
    public const string Exclude = "exclude";
    public const string Skip = "skip";
    public const string Track = "track";

    /// <summary>The rules of every repository that has any.</summary>
    public static Dictionary<string, RepoRules> Load(SqliteConnection c) =>
        c.Query("SELECT repo_path, kind, pattern FROM repo_rules ORDER BY pattern",
                r => (Repo: r.GetString(0), Kind: r.GetString(1), Pattern: r.GetString(2)))
            .GroupBy(row => row.Repo, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => new RepoRules(
                g.Where(x => x.Kind == Include).Select(x => x.Pattern).ToList(),
                g.Where(x => x.Kind == Exclude).Select(x => x.Pattern).ToList(),
                g.Any(x => x.Kind == Skip),
                g.Any(x => x.Kind == Track)), StringComparer.Ordinal);
}
