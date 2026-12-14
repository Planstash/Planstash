namespace Planstash.Core.Models;

/// <summary>Plans closed or cancelled for a while leave the default lists. Searching still finds them.</summary>
public static class PlanArchive
{
    public const int DefaultDays = 30;

    public const int MaxDays = 3650;
}
