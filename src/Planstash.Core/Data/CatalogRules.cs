using System.Globalization;
using Planstash.Core.Exceptions;

namespace Planstash.Core.Data;

internal static class CatalogRules
{
    public static void RequireInitialized(PlanstashDbContext db)
    {
        if (!db.Roots.Any() && !db.Plans.Any())
            throw new PlanstashException("not_initialized", "No folder is tracked yet. Run: planstash scan <folder>");
    }

    public static bool Matches(string? query, params string?[] fields) =>
        string.IsNullOrWhiteSpace(query)
        || fields.Any(f => f is not null
            && CultureInfo.InvariantCulture.CompareInfo.IndexOf(f, query.Trim(), CompareOptions.IgnoreCase) >= 0);
}
