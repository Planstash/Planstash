namespace Planstash.Core.Models;

/// <summary>One read of a plan's content by an agent.</summary>
public sealed record PlanAccess(string At, string Actor);
