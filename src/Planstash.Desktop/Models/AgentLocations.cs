namespace Planstash.Desktop.Models;

/// <summary>Where agents keep their settings. Injected so that tests never touch the real files.</summary>
public sealed record AgentLocations(string Home, string ApplicationData, string Applications, string? CodexHome, string? SearchPath)
{
    public static AgentLocations Current() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "/Applications",
        Environment.GetEnvironmentVariable("CODEX_HOME"),
        Environment.GetEnvironmentVariable("PATH"));

    /// <summary>A desktop app starts with a short PATH, so common install folders are searched too.</summary>
    public string? FindExecutable(string name)
    {
        var file = OperatingSystem.IsWindows() ? name + ".exe" : name;
        return (SearchPath?.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries) ?? [])
            .Concat([Path.Combine(Home, ".local", "bin"), Path.Combine(Home, ".claude", "local"), "/opt/homebrew/bin", "/usr/local/bin"])
            .Select(folder => Path.Combine(folder, file))
            .FirstOrDefault(File.Exists);
    }
}
