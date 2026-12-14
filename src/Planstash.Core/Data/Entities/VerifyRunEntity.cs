namespace Planstash.Core.Data.Entities;

internal sealed class VerifyRunEntity
{
    public long Id { get; set; }
    public long PlanId { get; set; }
    public PlanEntity Plan { get; set; } = null!;
    public required string At { get; set; }
    public required string Command { get; set; }
    public bool Passed { get; set; }
    public int? ExitCode { get; set; }
    public long DurationMs { get; set; }
    public required string OutputTail { get; set; }
    public required string Actor { get; set; }
}
