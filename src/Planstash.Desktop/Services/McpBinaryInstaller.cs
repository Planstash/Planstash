using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services;

public sealed class McpBinaryInstaller(string shippedPath, string installedPath) : IMcpBinaryInstaller
{
    public string InstalledPath => installedPath;

    public bool CanInstall => File.Exists(installedPath) || File.Exists(shippedPath);

    public string Install()
    {
        if (IsOutdated())
        {
            Directory.CreateDirectory(Path.GetDirectoryName(installedPath)!);
            // Move over the old file instead of writing into it: an agent may be running it.
            var staged = installedPath + ".new";
            File.Copy(shippedPath, staged, overwrite: true);
            File.Move(staged, installedPath, overwrite: true);
        }
        return File.Exists(installedPath)
            ? installedPath
            : throw new IOException("This build has no command line binary to install.");
    }

    public void RefreshIfInstalled()
    {
        if (!File.Exists(installedPath)) return;
        try
        {
            Install();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The old copy keeps working; the next start tries again.
        }
    }

    private bool IsOutdated() =>
        File.Exists(shippedPath)
        && (!File.Exists(installedPath) || File.GetLastWriteTimeUtc(shippedPath) > File.GetLastWriteTimeUtc(installedPath));
}
