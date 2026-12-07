namespace Planstash.Core.Models;

public sealed record ActivitySummary(
    int Opened,
    int Closed,
    int InProgress,
    IReadOnlyList<StuckPlan> Stuck,
    IReadOnlyList<ActorCount> Actors,
    IReadOnlyList<DailyCount> Daily);
