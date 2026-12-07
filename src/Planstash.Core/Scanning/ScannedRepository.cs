using Planstash.Core.Models;

namespace Planstash.Core.Scanning;

internal sealed record ScannedRepository(string Path, List<FoundFile> Files, List<string> Unreadable, bool Reachable, RepoRules Rules);
