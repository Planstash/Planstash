namespace Planstash.Core.Models;

/// <summary>How a plan's text differs from an earlier one. At is when that text was read or saved.</summary>
public sealed record PlanChanges(ChangeBase Since, string At, IReadOnlyList<DiffLine> Lines);
