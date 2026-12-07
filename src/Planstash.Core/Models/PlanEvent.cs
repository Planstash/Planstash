namespace Planstash.Core.Models;

public sealed record PlanEvent(string At, string? From, string To, string Actor, string? Note);
