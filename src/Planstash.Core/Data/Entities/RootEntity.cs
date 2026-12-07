namespace Planstash.Core.Data.Entities;

internal sealed class RootEntity
{
    public long Id { get; set; }
    public required string Path { get; set; }
    public string? LastAttemptAt { get; set; }
    public string? LastSuccessAt { get; set; }
    public string? LastError { get; set; }
    public string? RemovedAt { get; set; }
}
