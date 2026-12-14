namespace Planstash.Core.Data.Entities;

internal sealed class ProfileRepoEntity
{
    public long ProfileId { get; set; }
    public required string RepoPath { get; set; }
}
