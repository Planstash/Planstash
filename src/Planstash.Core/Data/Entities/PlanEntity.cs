namespace Planstash.Core.Data.Entities;

internal sealed class PlanEntity
{
    public long Id { get; set; }
    public long? RepoId { get; set; }
    public RepoEntity? Repo { get; set; }
    public required string Source { get; set; }
    public required string Title { get; set; }
    public string? RelPath { get; set; }
    public string? Markdown { get; set; }
    public string? ContentHash { get; set; }
    public long? Size { get; set; }
    public long? Mtime { get; set; }
    public string? FileStatus { get; set; }
    public string? LocalStatus { get; set; }
    public string? LocalSnapshot { get; set; }
    public string? VerifyCommand { get; set; }
    public string Availability { get; set; } = "ok";
    public long Revision { get; set; } = 1;
    public required string UpdatedAt { get; set; }
    public string? RequestId { get; set; }
    public string? RequestHash { get; set; }
    public int TasksDone { get; set; }
    public int TasksTotal { get; set; }
    public string Priority { get; set; } = "normal";
    public long? GroupId { get; set; }
    public GroupEntity? Group { get; set; }
    public ClaimEntity? Claim { get; set; }
    public ICollection<TagEntity> Tags { get; } = [];
    public ICollection<NoteEntity> Notes { get; } = [];
    public ICollection<LinkEntity> Dependencies { get; } = [];
}
