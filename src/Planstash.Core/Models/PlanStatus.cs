namespace Planstash.Core.Models;

public static class PlanStatus
{
    public const string Open = "open";
    public const string InProgress = "in_progress";
    public const string Closed = "closed";
    public const string Cancelled = "cancelled";
    public const string Unknown = "unknown";

    /// <summary>Values a user or an MCP client may set.</summary>
    public static readonly IReadOnlyList<string> Settable = [Open, InProgress, Closed, Cancelled];

    /// <summary>Maps a front matter value to a status, or null when it is not recognised.</summary>
    public static string? FromSource(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "open" or "todo" => Open,
        "in_progress" or "doing" or "wip" => InProgress,
        "closed" or "done" or "completed" => Closed,
        "cancelled" or "canceled" or "abandoned" => Cancelled,
        _ => null,
    };
}
