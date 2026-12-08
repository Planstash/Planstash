namespace Planstash.Desktop.Abstractions;

/// <summary>Starting with the user's session, hidden behind the tray icon.</summary>
public interface IAutoStart
{
    /// <summary>The argument the system passes, so that no window opens.</summary>
    const string HiddenArgument = "--hidden";

    /// <summary>False for builds that have no stable place, such as one run from a disk image.</summary>
    bool IsSupported { get; }

    bool IsEnabled { get; }

    void SetEnabled(bool enabled);
}
