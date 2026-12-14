namespace Planstash.Core.Data.Entities;

internal sealed class TagEntity
{
    public long PlanId { get; set; }
    public required string Name { get; set; }
}
