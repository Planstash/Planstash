namespace Planstash.Desktop.Abstractions;

/// <summary>Hands files to the operating system.</summary>
public interface IShellService
{
    void OpenFile(string path);

    /// <summary>Shows the file selected in the system file manager.</summary>
    void RevealFile(string path);
}
