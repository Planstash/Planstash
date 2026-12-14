namespace Planstash.Cli.Commands;

internal static class CommandOptions
{
    public static string? Value(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>The values of an option that may be given several times.</summary>
    public static IReadOnlyList<string> Values(string[] args, string name) =>
        args.Zip(args.Skip(1)).Where(p => p.First == name).Select(p => p.Second).ToList();
}
