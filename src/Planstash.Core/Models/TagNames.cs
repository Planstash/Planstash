namespace Planstash.Core.Models;

/// <summary>The form of a tag: lower case, without a leading #, one word.</summary>
public static class TagNames
{
    public const int MaxLength = 32;
    public const int MaxPerPlan = 8;

    public static string Normalize(string tag) => tag.Trim().TrimStart('#').ToLowerInvariant();

    public static bool IsValid(string tag) =>
        tag.Length is > 0 and <= MaxLength && tag.All(c => char.IsLetterOrDigit(c) || c is '-' or '_');

    /// <summary>The tags in text a person typed, separated by commas or spaces.</summary>
    public static IReadOnlyList<string> Split(string text) =>
        text.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).Select(Normalize).Where(t => t.Length > 0).Distinct().ToList();
}
