namespace Planstash.Cli.Commands;

internal static class CommandOptions
{
    public static string? Value(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>Whether <paramref name="args"/> holds only these options, each value option followed by its value.</summary>
    public static bool Only(string[] args, string[] values, string[] flags)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (flags.Contains(args[i])) continue;
            if (!values.Contains(args[i]) || ++i == args.Length) return false;
        }
        return true;
    }

    /// <summary>The values of an option that may be given several times.</summary>
    public static IReadOnlyList<string> Values(string[] args, string name) =>
        args.Zip(args.Skip(1)).Where(p => p.First == name).Select(p => p.Second).ToList();
}
