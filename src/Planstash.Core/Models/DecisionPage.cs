namespace Planstash.Core.Models;

public sealed record DecisionPage(IReadOnlyList<DecisionNote> Decisions, int Total, string? NextCursor);
