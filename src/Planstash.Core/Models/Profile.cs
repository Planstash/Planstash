namespace Planstash.Core.Models;

public sealed record Profile(
    string Name, string Access, bool AllRepositories, bool IncludeUnassigned, IReadOnlyList<string> Repositories);
