namespace Planstash.Core.Data.Entities;

internal sealed class NoteEntity
{
    public long Id { get; set; }
    public long PlanId { get; set; }
    public PlanEntity Plan { get; set; } = null!;
    public required string At { get; set; }
    public required string Actor { get; set; }
    public string? SessionLabel { get; set; }
    public required string Kind { get; set; }
    public required string Body { get; set; }
    public string? Branch { get; set; }
    public string? HeadCommit { get; set; }
    public string? SupersededAt { get; set; }
}
