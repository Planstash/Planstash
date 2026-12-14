namespace Planstash.Core.Models;

/// <summary>What happened since a moment, grouped by repository. Since and GeneratedAt are UTC, ISO 8601.</summary>
public sealed record StandupReport(string Since, string GeneratedAt, IReadOnlyList<StandupRepository> Repositories);
