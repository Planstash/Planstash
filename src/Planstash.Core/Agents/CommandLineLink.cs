using Planstash.Core.Abstractions;

namespace Planstash.Core.Agents;

/// <summary>A link in /usr/local/bin, which is on every macOS PATH, to the installed binary.</summary>
public sealed class CommandLineLink(IMcpBinaryInstaller installer, IProcessRunner processes, string linkPath) : ICommandLineLink
{
    public bool IsAdded => new FileInfo(linkPath).LinkTarget == installer.InstalledPath;

    public void Add()
    {
        var existing = new FileInfo(linkPath);
        if (existing.Exists && existing.LinkTarget is null)
            throw new IOException($"{linkPath} is another program; it is left alone.");
        AsAdministrator(
            "\"/bin/mkdir -p \" & quoted form of item 1 of argv & \" && /bin/ln -sfn \" & quoted form of item 2 of argv & \" \" & quoted form of item 3 of argv",
            Path.GetDirectoryName(linkPath)!, installer.Install(), linkPath);
    }

    public void Remove()
    {
        if (IsAdded) AsAdministrator("\"/bin/rm \" & quoted form of item 1 of argv", linkPath);
    }

    // Paths travel as arguments and are quoted by AppleScript, never pasted into the script.
    private void AsAdministrator(string command, params string[] arguments) => processes.Run("/usr/bin/osascript",
        ["-e", "on run argv", "-e", $"do shell script {command} with administrator privileges", "-e", "end run", .. arguments]);
}
