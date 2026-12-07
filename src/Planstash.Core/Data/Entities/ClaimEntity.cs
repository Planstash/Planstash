namespace Planstash.Core.Data.Entities;

internal sealed class ClaimEntity
{
    public long PlanId { get; set; }
    public required string Token { get; set; }
    public required string Actor { get; set; }
    public required string SessionLabel { get; set; }
    public string? Branch { get; set; }
    public string? Worktree { get; set; }
    public string? HeadCommit { get; set; }
    public required string ClaimedAt { get; set; }
    public required string ExpiresAt { get; set; }
    public int TtlMinutes { get; set; }
}
