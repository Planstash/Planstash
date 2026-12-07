using System.Text.RegularExpressions;

namespace Planstash.Core.Scanning;

/// <summary>Which folders are walked and which files count as plans by default.</summary>
internal static partial class PlanCandidateRules
{
    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
        { ".git", "node_modules", ".venv", "bin", "obj", "dist", "build" };

    public static bool IsSkippedDirectory(string name) => SkippedDirectories.Contains(name);

    [GeneratedRegex(@"(?<!\p{L})plan(s|i|ı)?(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlanWord();

    /// <summary>The default plan locations, applied to a '/'-separated path relative to the repository.</summary>
    public static bool IsPlanCandidate(string relativePath)
    {
        if (!relativePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return false;
        var parts = relativePath.Split('/');
        var name = parts[^1];
        if (name.Equals("README.md", StringComparison.OrdinalIgnoreCase)
            || name.Equals("AGENTS.md", StringComparison.OrdinalIgnoreCase)) return false;

        var top = parts.Length > 1 ? parts[0].ToLowerInvariant() : null;
        if (top is ".local-planning" or ".planning" or "plans") return true;
        return top is null or "docs" or "local-docs" && PlanWord().IsMatch(Path.GetFileNameWithoutExtension(name));
    }
}
