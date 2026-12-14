using System.Globalization;
using System.Text.RegularExpressions;
using Planstash.Core.Exceptions;

namespace Planstash.Core.Services;

/// <summary>Where a standup starts: a span such as 24h or 7d, or a local date such as 2026-12-14.</summary>
public static partial class StandupWindow
{
    [GeneratedRegex("^(?<count>[1-9][0-9]{0,4})(?<unit>[hd])$")]
    private static partial Regex Span();

    public static DateTimeOffset Parse(string text, DateTimeOffset now)
    {
        var value = text.Trim();
        var span = Span().Match(value);
        if (span.Success)
        {
            var count = int.Parse(span.Groups["count"].Value, CultureInfo.InvariantCulture);
            return now - (span.Groups["unit"].Value == "h" ? TimeSpan.FromHours(count) : TimeSpan.FromDays(count));
        }
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local));
        throw new PlanstashException("invalid_input", "since must be like 24h, 7d or a date such as 2026-12-14.");
    }

    /// <summary>Local midnight of the day <paramref name="days"/> - 1 days before today, the start of a period.</summary>
    public static DateTimeOffset StartOfDays(int days, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.ToLocalTime().DateTime);
        return new DateTimeOffset(today.AddDays(1 - days).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local));
    }
}
