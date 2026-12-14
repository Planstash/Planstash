using System.Text.RegularExpressions;

namespace Planstash.Core.Documents;

/// <summary>
/// The repository paths a plan's Markdown mentions, in backticks or as link targets. A path must have a folder and
/// either a known file extension or a trailing slash, so that words such as "and/or" or "Planstash.Core" are not paths.
/// </summary>
internal static partial class PlanReferences
{
    public const int Max = 200;

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "cs", "csproj", "props", "targets", "sln", "slnx", "md", "markdown", "json", "yml", "yaml", "xml", "resx", "axaml",
        "razor", "ts", "tsx", "js", "jsx", "mjs", "py", "go", "rs", "java", "kt", "swift", "rb", "php", "c", "h", "cc",
        "cpp", "hpp", "sql", "sh", "ps1", "toml", "txt", "html", "css", "scss", "gradle", "plist", "ini", "cfg", "lock",
        "proto", "vue", "svelte",
    };

    [GeneratedRegex("`([^`\\r\\n]{1,300})`")]
    private static partial Regex Code();

    [GeneratedRegex(@"\]\(([^)\s]+)\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"^(?:[\w\-.]+/)+(?:[\w\-.]+)?$")]
    private static partial Regex Shape();

    [GeneratedRegex(@":\d+(?::\d+)?$")]
    private static partial Regex LineSuffix();

    public static IReadOnlyList<string> Find(string markdown)
    {
        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in Code().Matches(markdown))
            Add(found, seen, match.Groups[1].Value);
        foreach (Match match in Link().Matches(markdown))
            Add(found, seen, match.Groups[1].Value);
        return found;
    }

    private static void Add(List<string> found, HashSet<string> seen, string candidate)
    {
        if (found.Count >= Max) return;
        var path = Clean(candidate);
        if (path is not null && seen.Add(path)) found.Add(path);
    }

    private static string? Clean(string text)
    {
        var value = text.Trim().Replace('\\', '/');
        var cut = value.IndexOfAny(['#', '?']);
        if (cut >= 0) value = value[..cut];
        value = LineSuffix().Replace(value, "");
        if (value.StartsWith("./", StringComparison.Ordinal)) value = value[2..];
        if (value.Length is 0 or > 300 || value.Contains("://", StringComparison.Ordinal) || value.Contains(':')) return null;
        if (!Shape().IsMatch(value)) return null;

        var segments = value.Split('/');
        if (segments.Any(s => s is "." or "..")) return null;
        var last = segments[^1];
        var isFolder = last.Length == 0;
        if (!isFolder && !(Path.GetExtension(last) is { Length: > 1 } ext && Extensions.Contains(ext[1..]))) return null;
        return value;
    }
}
