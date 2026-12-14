namespace Planstash.Core.Data.Entities;

internal sealed class QuestionEntity
{
    public long Id { get; set; }
    public long PlanId { get; set; }
    public PlanEntity Plan { get; set; } = null!;
    public required string At { get; set; }
    public required string Actor { get; set; }
    public required string Text { get; set; }
    public string? AnsweredAt { get; set; }
    public string? AnsweredBy { get; set; }
    public string? Answer { get; set; }
}
