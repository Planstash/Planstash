namespace Planstash.Core.Data.Entities;

internal sealed class ScanLeaseEntity
{
    public long RootId { get; set; }
    public required string Owner { get; set; }
    public long ExpiresAt { get; set; }
}
