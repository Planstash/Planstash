using System.Security.Cryptography;
using System.Text;
using Planstash.Core.Documents;
using Planstash.Core.Models;

namespace Planstash.Core.Scanning;

/// <summary>Reads the plan candidates of one repository.</summary>
internal static class RepositoryWalker
{
    public static ScannedRepository Walk(
        string repo, List<KnownPlan> known, RepoRules rules, List<string> issues, CancellationToken cancellation)
    {
        var files = new List<FoundFile>();
        var unreadable = new List<string>();
        if (RepositoryDiscovery.ProbeDirectory(repo) is { } error)
        {
            issues.Add(error);
            return new(repo, files, unreadable, Reachable: false, rules);
        }

        var byPath = known.ToDictionary(k => k.Path, StringComparer.Ordinal);
        var pending = new Stack<DirectoryInfo>(rules.Skip ? [] : [new DirectoryInfo(repo)]);
        while (pending.TryPop(out var directory))
        {
            cancellation.ThrowIfCancellationRequested();
            FileSystemInfo[] entries;
            try
            {
                entries = directory.GetFileSystemInfos();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                issues.Add(RepositoryDiscovery.Describe(directory.FullName, e));
                unreadable.Add(Relative(repo, directory.FullName) + "/");
                continue;
            }

            foreach (var entry in entries)
            {
                if (entry.LinkTarget is not null) continue;
                if (entry is DirectoryInfo child)
                {
                    // Nested working copies are their own sources.
                    if (!PlanCandidateRules.IsSkippedDirectory(child.Name) && !Path.Exists(Path.Combine(child.FullName, ".git")))
                        pending.Push(child);
                    continue;
                }

                var relative = Relative(repo, entry.FullName);
                if (!PathPattern.IsTracked(relative, rules, Path.GetFileName(repo))) continue;
                var file = (FileInfo)entry;
                try
                {
                    var mtime = file.LastWriteTimeUtc.Ticks;
                    if (byPath.TryGetValue(relative, out var old) && old.Size == file.Length && old.Mtime == mtime
                        && old.Availability == Availability.Ok && old.HasVersion)
                    {
                        files.Add(new(relative, old.Hash, file.Length, mtime, null));
                    }
                    else if (file.Length > ScanLimits.MaxFileBytes)
                    {
                        issues.Add($"{file.FullName}: larger than 2 MiB, skipped.");
                        unreadable.Add(relative);
                    }
                    else
                    {
                        var bytes = File.ReadAllBytes(file.FullName);
                        var text = Encoding.UTF8.GetString(bytes);
                        var document = PlanDocument.Parse(text, Path.GetFileNameWithoutExtension(file.Name));
                        files.Add(new(relative, Convert.ToHexString(SHA256.HashData(bytes)), file.Length, mtime, document, text));
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    issues.Add(RepositoryDiscovery.Describe(file.FullName, e));
                    unreadable.Add(relative);
                }
            }
        }
        return new(repo, files, unreadable, Reachable: true, rules);
    }

    public static string Relative(string repo, string path) => Path.GetRelativePath(repo, path).Replace('\\', '/');
}
