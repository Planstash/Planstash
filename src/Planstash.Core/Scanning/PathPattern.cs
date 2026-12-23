using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using Planstash.Core.Models;

namespace Planstash.Core.Scanning;

/// <summary>Matches relative paths against the user's patterns, ignoring case.</summary>
public static class PathPattern
{
    private static readonly ConcurrentDictionary<string, Regex> Compiled = new(StringComparer.Ordinal);

    public static bool Matches(string pattern, string path) => Compiled.GetOrAdd(pattern, Compile).IsMatch(path);

    public static bool MatchesAny(IEnumerable<string> patterns, string path) => patterns.Any(p => Matches(p, path));

    /// <summary>Whether a Markdown file of the repository or folder named <paramref name="folder"/> is a plan under these rules.</summary>
    public static bool IsTracked(string path, RepoRules rules, string folder) =>
        !rules.Skip
        && path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
        && (PlanCandidateRules.IsPlanCandidate(path, folder) || MatchesAny(rules.Include, path))
        && !MatchesAny(rules.Exclude, path);

    private static Regex Compile(string pattern)
    {
        var text = pattern.Trim().Replace('\\', '/').TrimStart('/');
        // "folder/" means everything in it.
        if (text.EndsWith('/')) text += "**";
        var regex = new StringBuilder("^");
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '*')
            {
                var folder = i + 2 < text.Length && text[i + 2] == '/';
                regex.Append(folder ? "(?:.*/)?" : ".*");
                i += folder ? 2 : 1;
            }
            else
            {
                regex.Append(text[i] switch { '*' => "[^/]*", '?' => "[^/]", var c => Regex.Escape(c.ToString()) });
            }
        }
        return new Regex(regex.Append('$').ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));
    }
}
