namespace Planstash.Core.Models;

/// <summary>A question an agent asked the user about a plan, and the answer once there is one.</summary>
public sealed record PlanQuestion(
    long Id,
    string At,
    string Actor,
    string Text,
    string? AnsweredAt,
    string? AnsweredBy,
    string? Answer);
