namespace Planstash.Core.Data.Entities;

internal sealed class EventEntity
{
    public long Id { get; set; }
    public long PlanId { get; set; }
    public PlanEntity Plan { get; set; } = null!;
    public required string At { get; set; }
    public string? FromStatus { get; set; }
    public required string ToStatus { get; set; }
    public required string Actor { get; set; }
    public string? Note { get; set; }
}
