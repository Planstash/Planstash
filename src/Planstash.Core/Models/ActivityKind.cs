namespace Planstash.Core.Models;

public static class ActivityKind
{
    public const string Status = "status";

    /// <summary>A scan saw a file for the first time. Not work anyone started.</summary>
    public const string Found = "found";

    public const string Note = "note";
    public const string Claim = "claim";
    public const string Read = "read";
}
