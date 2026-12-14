namespace Planstash.Desktop.ViewModels;

/// <summary>One dependency as points from the plan waited for to the plan waiting.</summary>
public sealed record GraphLine(IReadOnlyList<(double X, double Y)> Points, bool IsFromTopBlocker, bool IsResolved);
