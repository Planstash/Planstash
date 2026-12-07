namespace Planstash.Core.Scanning;

/// <summary>Finds Git working copies under a root.</summary>
internal static class RepositoryDiscovery
{
    public static string? ProbeDirectory(string path)
    {
        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(path).GetEnumerator();
            entries.MoveNext();
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Describe(path, e);
        }
    }

    public static string Describe(string path, Exception e) =>
        e is UnauthorizedAccessException && OperatingSystem.IsMacOS()
            ? $"{path}: permission denied. Allow the app that starts Planstash under System Settings > Privacy & Security > Files and Folders."
            : $"{path}: {e.Message}";

    public static void Discover(string directory, int depth, SortedSet<string> found, List<string> issues, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var marker = Path.Combine(directory, ".git");
        if (Directory.Exists(marker))
        {
            found.Add(directory);
            return;
        }
        if (File.Exists(marker))
        {
            if (IsLinkedCheckout(marker)) issues.Add($"{directory}: worktree or submodule, not included by default.");
            else found.Add(directory);
            return;
        }
        if (depth >= ScanLimits.MaxDiscoveryDepth) return;

        try
        {
            foreach (var child in new DirectoryInfo(directory).EnumerateDirectories())
                if (child.LinkTarget is null && !PlanCandidateRules.IsSkippedDirectory(child.Name))
                    Discover(child.FullName, depth + 1, found, issues, cancellation);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            issues.Add(Describe(directory, e));
        }
    }

    public static bool IsLinkedCheckout(string marker)
    {
        try
        {
            var target = File.ReadAllText(marker).Replace('\\', '/');
            return target.Contains("/.git/worktrees/") || target.Contains("/.git/modules/");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
