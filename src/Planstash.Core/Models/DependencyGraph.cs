namespace Planstash.Core.Models;

/// <summary>Plans joined by dependencies. Unlinked counts the plans of the selection that have none.</summary>
public sealed record DependencyGraph(IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges, int Unlinked);

/// <summary>Blocks counts the unfinished plans that wait for this one, directly or through other unfinished plans.</summary>
public sealed record GraphNode(PlanSummary Plan, bool InScope, int Blocks);

/// <summary>The plan <paramref name="To"/> waits for the plan <paramref name="From"/>.</summary>
public sealed record GraphEdge(string From, string To);
