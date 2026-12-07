namespace Planstash.Core.Data.Entities;

internal sealed class LinkEntity
{
    public long PlanId { get; set; }
    public long DependsOnId { get; set; }
    public PlanEntity DependsOn { get; set; } = null!;
}
