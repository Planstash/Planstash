namespace Planstash.Core.Models;

/// <summary>
/// What the user chose for one repository, on top of the default plan locations. Patterns are relative to
/// the repository, use '/', and accept *, ** and ?. A single file is its own pattern. Exclude wins.
/// </summary>
public sealed record RepoRules(
    IReadOnlyList<string> Include,
    IReadOnlyList<string> Exclude,
    bool Skip = false,
    bool TrackLinked = false)
{
    public static RepoRules Default { get; } = new([], []);
}
