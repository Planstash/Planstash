namespace Planstash.Core.Data.Entities;

internal sealed class ClaimLogEntity
{
    public long Id { get; set; }
    public long PlanId { get; set; }
    public PlanEntity Plan { get; set; } = null!;
    public required string At { get; set; }
    public required string Actor { get; set; }
    public required string SessionLabel { get; set; }
}
