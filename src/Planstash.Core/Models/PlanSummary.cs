using System.Text.Json.Serialization;

namespace Planstash.Core.Models;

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
    string UpdatedAt,
    PlanClaim? Claim,
    string? LastNoteAt,
    int TasksDone,
    int TasksTotal,
    string Priority,
    string? Group,
    IReadOnlyList<string> BlockedBy,
    IReadOnlyList<string> Tags,
    bool Archived,
    bool Waiting)
{
    /// <summary>A plan whose file exists would be found by the next scan, so only the others can be deleted.</summary>
    [JsonIgnore]
    public bool CanDelete => Source == PlanSource.App || Availability == Models.Availability.Missing;

    /// <summary>Something the caller should fix, although the change was made. Set by a release or by closing a plan.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Warning { get; init; }
}
