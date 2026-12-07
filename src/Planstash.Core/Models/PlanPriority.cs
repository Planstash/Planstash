namespace Planstash.Core.Models;

public static class PlanPriority
{
    public const string Normal = "normal";
    public const string High = "high";

    public static readonly IReadOnlyList<string> All = [Normal, High];
}
