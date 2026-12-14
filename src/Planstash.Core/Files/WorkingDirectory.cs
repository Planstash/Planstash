namespace Planstash.Core.Files;

/// <summary>Relates a folder an agent is working in to a tracked repository.</summary>
internal static class WorkingDirectory
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static bool IsInside(string path, string folder) =>
        path.Equals(folder, PathComparison)
        || path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, PathComparison);

    /// <summary>Compares the text of two paths; nothing is read from disk.</summary>
    public static bool IsSame(string path, string other) =>
        Path.IsPathFullyQualified(path) && !path.Contains('\0') && Normalize(path).Equals(Normalize(other), PathComparison);

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    /// <summary>For a folder in a Git worktree, the main working copy it belongs to; otherwise null.</summary>
    public static string? MainCheckout(string path)
    {
        for (var directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
        {
            var marker = Path.Combine(directory.FullName, ".git");
            if (Directory.Exists(marker)) return null;
            if (!File.Exists(marker)) continue;
            try
            {
                var target = File.ReadAllText(marker).Trim();
                if (!target.StartsWith("gitdir:", StringComparison.Ordinal)) return null;
                var gitDirectory = Path.GetFullPath(target["gitdir:".Length..].Trim(), directory.FullName).Replace('\\', '/');
                var at = gitDirectory.IndexOf("/.git/worktrees/", StringComparison.Ordinal);
                return at < 0 ? null : Path.GetFullPath(gitDirectory[..at]);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
        return null;
    }
}
