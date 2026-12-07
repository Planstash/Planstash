namespace Planstash.Desktop.Abstractions;

/// <summary>
/// Keeps a copy of the command line binary at a path that survives app updates and moves, because
/// agents store that path.
/// </summary>
public interface IMcpBinaryInstaller
{
    string InstalledPath { get; }

    /// <summary>False when there is neither an installed copy nor one shipped next to the app.</summary>
    bool CanInstall { get; }

    /// <summary>Copies the shipped binary if it is newer than the installed one, and returns the installed path.</summary>
    string Install();

    /// <summary>Brings an existing copy up to date, so it can read the catalog a newer app upgraded.</summary>
    void RefreshIfInstalled();
}
