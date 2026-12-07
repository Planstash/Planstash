using System.Globalization;
using System.Security.Cryptography;
using Planstash.Core.Abstractions;

namespace Planstash.Core.Agents;

public sealed class McpBinaryInstaller(string shippedPath, string installedPath) : IMcpBinaryInstaller
{
    public string InstalledPath => installedPath;

    public bool CanInstall => File.Exists(installedPath) || File.Exists(shippedPath);

    public string Install()
    {
        if (IsOutdated())
        {
            Directory.CreateDirectory(Path.GetDirectoryName(installedPath)!);
            var staged = installedPath + ".new";
            File.Copy(shippedPath, staged, overwrite: true);
            // Windows does not replace a running program, but lets it be renamed out of the way.
            if (OperatingSystem.IsWindows() && File.Exists(installedPath))
                File.Move(installedPath, $"{installedPath}.old-{DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture)}");
            // Elsewhere the new file takes the name; a running agent keeps the one it opened.
            File.Move(staged, installedPath, overwrite: true);
        }
        RemoveLeftovers();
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

    // Content decides, not file dates: a downgrade or a re-signed build must replace the copy too.
    private bool IsOutdated() =>
        File.Exists(shippedPath)
        && !string.Equals(Path.GetFullPath(shippedPath), Path.GetFullPath(installedPath), StringComparison.Ordinal)
        && (!File.Exists(installedPath) || !Hash(shippedPath).SequenceEqual(Hash(installedPath)));

    private static byte[] Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return SHA256.HashData(stream);
    }

    private void RemoveLeftovers()
    {
        var folder = Path.GetDirectoryName(installedPath)!;
        if (!Directory.Exists(folder)) return;
        var name = Path.GetFileName(installedPath);
        foreach (var file in Directory.GetFiles(folder, name + ".old-*").Append(installedPath + ".new"))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Still running; removed another time.
            }
        }
    }
}
