using System.Text.RegularExpressions;

namespace Planstash.Core.Scanning;

/// <summary>Which folders are walked and which files count as plans by default.</summary>
internal static partial class PlanCandidateRules
{
    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
        { ".git", "node_modules", ".venv", "bin", "obj", "dist", "build" };

    private static readonly HashSet<string> PlanFolders = new(StringComparer.OrdinalIgnoreCase)
        { "plans", ".plans", ".planning", ".local-planning" };

    private static readonly HashSet<string> DocumentFolders = new(StringComparer.OrdinalIgnoreCase)
        { "docs", "local-docs", "specs" };

    // Other people's code and test data, whose plans are not the repository's own.
    private static readonly HashSet<string> ForeignFolders = new(StringComparer.OrdinalIgnoreCase)
        { "vendor", "third_party", "Pods", "site-packages", "target", "coverage", "testdata", "fixtures" };

    public static bool IsSkippedDirectory(string name) => SkippedDirectories.Contains(name);

    [GeneratedRegex(@"(?<!\p{L})plan(s|i|ı)?(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlanWord();

    /// <summary>
    /// The default plan locations, applied to a '/'-separated path relative to the repository.
    /// <paramref name="folder"/> is the repository's own name: a tracked folder can be the plan folder itself,
    /// such as ~/.claude/plans.
    /// </summary>
    public static bool IsPlanCandidate(string relativePath, string folder)
    {
        if (!relativePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return false;
        var parts = relativePath.Split('/');
        var name = parts[^1];
        if (name.Equals("README.md", StringComparison.OrdinalIgnoreCase)
            || name.Equals("AGENTS.md", StringComparison.OrdinalIgnoreCase)) return false;

        var folders = parts[..^1];
        var title = Path.GetFileNameWithoutExtension(name);
        var named = PlanWord().IsMatch(title);
        if (folders.Length == 0 ? named : PlanFolders.Contains(folders[0]) || (named && DocumentFolders.Contains(folders[0]))) return true;
        if (folders.Any(ForeignFolders.Contains)) return false;
        return PlanFolders.Contains(folder)
            || folders.Any(PlanFolders.Contains)
            || (named && folders.Any(DocumentFolders.Contains))
            || title.Equals("plan", StringComparison.OrdinalIgnoreCase)
            || title.EndsWith(".plan", StringComparison.OrdinalIgnoreCase);
    }
}
