namespace Planstash.Core.Models;

public static class ProfileName
{
    public const int MaxLength = 32;

    public static bool IsValid(string name) =>
        name.Length is > 0 and <= MaxLength && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
