namespace Planstash.Core.Models;

/// <summary>Related plans, typically across repositories. Done counts closed ones; cancelled ones are left out.</summary>
public sealed record PlanGroup(long Id, string Name, int Done, int Total);
