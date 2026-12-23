using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Planstash.Desktop.Services;

/// <summary>A <c>planstash://plan/PL-&lt;number&gt;</c> link. Any web page or document can hold one, so nothing else is accepted.</summary>
public static partial class PlanLink
{
    public const string Scheme = "planstash";

    public static string For(string planId) => $"{Scheme}://plan/{planId}";

    public static bool TryParse(string? link, [NotNullWhen(true)] out string? planId)
    {
        var match = Pattern().Match(link ?? "");
        planId = match.Success ? match.Groups[1].Value : null;
        return match.Success;
    }

    // At most 18 digits, so the number always fits a plan key.
    [GeneratedRegex(@"\Aplanstash://plan/(PL-[1-9][0-9]{0,17})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
