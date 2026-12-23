using System.Text;
using Planstash.Core.Documents;
using Planstash.Core.Models;

namespace Planstash.Core.Scanning;

/// <summary>Lists every Markdown file of a repository, so the user can choose before anything is tracked.</summary>
internal static class RepositoryPreviewer
{
    private const int MaxFiles = 500;

    public static List<FilePreview> Files(string repository, CancellationToken cancellation)
    {
        var files = new List<FilePreview>();
        var pending = new Stack<DirectoryInfo>([new DirectoryInfo(repository)]);
        while (files.Count < MaxFiles && pending.TryPop(out var directory))
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                foreach (var entry in directory.GetFileSystemInfos().OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                {
                    if (entry.LinkTarget is not null) continue;
                    if (entry is DirectoryInfo child)
                    {
                        if (!PlanCandidateRules.IsSkippedDirectory(child.Name) && !Path.Exists(Path.Combine(child.FullName, ".git")))
                            pending.Push(child);
                    }
                    else if (entry is FileInfo file && file.Extension.Equals(".md", StringComparison.OrdinalIgnoreCase)
                             && file.Length <= ScanLimits.MaxFileBytes && files.Count < MaxFiles)
                    {
                        var relative = RepositoryWalker.Relative(repository, file.FullName);
                        var document = PlanDocument.Parse(File.ReadAllText(file.FullName, Encoding.UTF8),
                            Path.GetFileNameWithoutExtension(file.Name));
                        files.Add(new(relative, document.Title, document.Status, PlanCandidateRules.IsPlanCandidate(relative, Path.GetFileName(repository))));
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The scan itself reports unreadable folders.
            }
        }
        return files.OrderByDescending(f => f.IsDefault).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
