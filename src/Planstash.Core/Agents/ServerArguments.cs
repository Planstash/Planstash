namespace Planstash.Core.Agents;

internal static class ServerArguments
{
    private const string ProfileOption = "--profile";

    public static string[] For(string? profile) =>
        string.IsNullOrEmpty(profile) ? ["mcp"] : ["mcp", ProfileOption, profile];

    public static string? Profile(IReadOnlyList<string?> arguments)
    {
        for (var i = 0; i + 1 < arguments.Count; i++)
            if (arguments[i] == ProfileOption) return arguments[i + 1];
        return null;
    }

    public static bool Valid(IReadOnlyList<string?> arguments) => arguments.SequenceEqual(For(Profile(arguments)));
}
