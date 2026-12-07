using Planstash.Core.Exceptions;

namespace Planstash.Core.Data;

/// <summary>The public form of a plan key: PL-&lt;number&gt;.</summary>
internal static class PlanId
{
    public static string Format(long key) => $"PL-{key}";

    public static long Parse(string id) =>
        id.StartsWith("PL-", StringComparison.OrdinalIgnoreCase) && long.TryParse(id.AsSpan(3), out var value)
            ? value
            : throw new PlanstashException("invalid_input", $"'{id}' is not a plan id. Expected PL-<number>.");
}
