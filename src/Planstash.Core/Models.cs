namespace Planstash.Core;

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

public static class Availability
{
    public const string Ok = "ok";
    public const string Missing = "missing";
    public const string Unavailable = "unavailable";
}

public sealed class PlanstashException(string code, string message, bool retryable = false, long? currentRevision = null)
    : Exception(message)
{
    public string Code { get; } = code;
    public bool Retryable { get; } = retryable;
    public long? CurrentRevision { get; } = currentRevision;
}

public sealed record RepositoryInfo(long Id, string Name, string RelativePath, string Path);

public sealed record PlanSummary(
    string Id,
    string Title,
    long? RepoId,
    string? Repo,
    string Status,
    string? SourceStatus,
    string Source,
    string? Path,
    string Availability,
    long Revision,
    string UpdatedAt);

public sealed record PlanEvent(string At, string? From, string To, string Actor, string? Note);

/// <summary>One read of a plan's content by an agent.</summary>
public sealed record PlanAccess(string At, string Actor);

public sealed record PlanDetail(
    PlanSummary Plan, string? Markdown, IReadOnlyList<PlanEvent> History, IReadOnlyList<PlanAccess> Accesses);

public sealed record PlanPage(IReadOnlyList<PlanSummary> Plans, int Total, string? NextCursor);

public sealed record ScanReport(
    string Root,
    bool Completed,
    int Repositories,
    int Files,
    int Added,
    int Updated,
    int Moved,
    int Missing,
    IReadOnlyList<string> Issues);
