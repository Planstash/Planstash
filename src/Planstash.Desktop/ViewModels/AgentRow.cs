using Planstash.Core.Abstractions;
using Planstash.Core.Models;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>One tool in Settings &gt; Agents.</summary>
public sealed record AgentRow(
    IAgentIntegration Integration, bool IsDetected, AgentConnectionState State, bool CanInstall, string Profile,
    IReadOnlyList<ProfileOption> Profiles)
{
    private ProfileOption? _selected;

    public ProfileOption Selected
    {
        get => _selected ??= Profiles.First(o => o.Value == Profile);
        set => _selected = value ?? _selected;
    }

    public bool ShowProfiles => Profiles.Count > 1 && (CanConnect || CanDisconnect);

    public string Name => Integration.Name;

    public string ConfigPath => Integration.ConfigPath;

    public string StateText => State switch
    {
        AgentConnectionState.Connected => Strings.AgentConnected,
        AgentConnectionState.OtherCommand => Strings.AgentOtherCommand,
        AgentConnectionState.Unreadable => Strings.AgentUnreadable,
        _ => IsDetected ? Strings.AgentNotConnected : Strings.AgentNotDetected,
    };

    public bool CanConnect => CanInstall && IsDetected
        && State is AgentConnectionState.NotConnected or AgentConnectionState.OtherCommand;

    public string ConnectLabel => State == AgentConnectionState.OtherCommand ? Strings.AgentUpdate : Strings.AgentAdd;

    public bool CanDisconnect => State is AgentConnectionState.Connected or AgentConnectionState.OtherCommand;
}
