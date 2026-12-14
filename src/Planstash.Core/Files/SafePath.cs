using System.Text;
using Planstash.Core.Scanning;

namespace Planstash.Core.Files;

internal static class SafePath
{
    /// <summary>
    /// Reads a plan file, refusing paths that leave the repository or pass through a link.
    /// Returns null when the file cannot be read.
    /// </summary>
    public static string? TryRead(string repository, string relativePath)
    {
        var full = Resolve(repository, relativePath);
        if (full is null) return null;

        try
        {
            if (new FileInfo(full).Length > ScanLimits.MaxFileBytes) return null;
            return File.ReadAllText(full, Encoding.UTF8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether a file or folder exists at <paramref name="relativePath"/> inside the repository. Null when the path
    /// cannot be resolved safely, so that the answer is unknown rather than missing.
    /// </summary>
    public static bool? Exists(string repository, string relativePath)
    {
        var full = Resolve(repository, relativePath);
        return full is null ? null : File.Exists(full) || Directory.Exists(full);
    }

    /// <summary>The full path inside the repository, or null when it leaves the repository or passes through a link.</summary>
    public static string? Resolve(string repository, string relativePath)
    {
        var root = Path.GetFullPath(repository);
        var full = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!full.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            return null;

        try
        {
            for (FileSystemInfo? part = new FileInfo(full);
                 part is not null && part.FullName.Length > root.Length;
                 part = part is FileInfo f ? f.Directory : ((DirectoryInfo)part).Parent)
                if (part.LinkTarget is not null) return null;
            return full;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
