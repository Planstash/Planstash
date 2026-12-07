namespace Planstash.Desktop.Abstractions;

/// <summary>Hands files to the operating system.</summary>
public interface IShellService
{
    void OpenFile(string path);

    /// <summary>Opens a web page in the default browser. Only https addresses are accepted.</summary>
    void OpenUrl(Uri url);

    /// <summary>Shows the file selected in the system file manager.</summary>
    void RevealFile(string path);
}
