namespace Planstash.Core.Data.Entities;

internal sealed class RepoEntity
{
    public long Id { get; set; }
    public long RootId { get; set; }
    public RootEntity Root { get; set; } = null!;
    public required string Path { get; set; }
    public required string RelPath { get; set; }
    public required string Name { get; set; }
}
