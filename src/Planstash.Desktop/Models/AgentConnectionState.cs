namespace Planstash.Desktop.Models;

public enum AgentConnectionState
{
    NotConnected,
    Connected,

    /// <summary>Registered, but starting a different command than this installation's.</summary>
    OtherCommand,

    /// <summary>The settings file cannot be edited safely, so it is left alone.</summary>
    Unreadable,
}
