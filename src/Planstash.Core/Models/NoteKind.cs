namespace Planstash.Core.Models;

public static class NoteKind
{
    public const string Handoff = "handoff";
    public const string Progress = "progress";
    public const string Decision = "decision";

    /// <summary>Written by Planstash when a live claim changes hands or is released by the user.</summary>
    public const string Takeover = "takeover";

    /// <summary>Written by Planstash when dependencies, priority or group change.</summary>
    public const string Change = "change";

    /// <summary>Kinds a caller may write.</summary>
    public static readonly IReadOnlyList<string> Writable = [Handoff, Progress, Decision];
}
