namespace Planstash.Desktop.Abstractions;

/// <summary>Window preferences.</summary>
public interface ISettingsStore
{
    string? Language { get; set; }

    /// <summary>"light", "dark", or null to follow the system.</summary>
    string? Theme { get; set; }

    bool AutoScan { get; set; }

    bool Notifications { get; set; }

    /// <summary>Whether the notes and history under a plan are open.</summary>
    bool ShowLog { get; set; }

    string? Hotkey { get; set; }

    /// <summary>One of off, startup, daily (default) or weekly.</summary>
    string UpdateInterval { get; set; }

    bool IncludePrereleases { get; set; }

    string? SkippedVersion { get; set; }

    DateTime? LastUpdateCheckUtc { get; set; }
}
