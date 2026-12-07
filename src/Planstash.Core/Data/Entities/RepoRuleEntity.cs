namespace Planstash.Core.Data.Entities;

internal sealed class RepoRuleEntity
{
    public required string RepoPath { get; set; }
    public required string Kind { get; set; }
    public required string Pattern { get; set; }
}
