using System.Globalization;

namespace Planstash.Core.Updates;

/// <summary>Semantic version ordering, enough for release tags such as v1.2.3 or 1.3.0-beta.2.</summary>
public static class ReleaseVersion
{
    public static bool IsNewer(string candidate, string current) =>
        Parse(candidate) is { } a && Parse(current) is { } b && Compare(a, b) > 0;

    private static (int[] Numbers, string[] Pre)? Parse(string text)
    {
        var value = text.Trim().TrimStart('v', 'V').Split('+')[0];
        var dash = value.IndexOf('-', StringComparison.Ordinal);
        var core = (dash < 0 ? value : value[..dash]).Split('.');
        var numbers = new int[3];
        if (core.Length is < 1 or > 3) return null;
        for (var i = 0; i < core.Length; i++)
            if (!int.TryParse(core[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i])) return null;
        return (numbers, dash < 0 ? [] : value[(dash + 1)..].Split('.'));
    }

    private static int Compare((int[] Numbers, string[] Pre) a, (int[] Numbers, string[] Pre) b)
    {
        for (var i = 0; i < 3; i++)
            if (a.Numbers[i] != b.Numbers[i]) return a.Numbers[i].CompareTo(b.Numbers[i]);
        // A release is newer than any of its pre-releases.
        if (a.Pre.Length == 0 || b.Pre.Length == 0) return b.Pre.Length.CompareTo(a.Pre.Length);
        for (var i = 0; i < Math.Min(a.Pre.Length, b.Pre.Length); i++)
        {
            var numeric = int.TryParse(a.Pre[i], out var x) & int.TryParse(b.Pre[i], out var y);
            var order = numeric ? x.CompareTo(y) : string.CompareOrdinal(a.Pre[i], b.Pre[i]);
            if (order != 0) return order;
        }
        return a.Pre.Length.CompareTo(b.Pre.Length);
    }
}
