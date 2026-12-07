namespace Planstash.Desktop.Abstractions;

/// <summary>Window preferences.</summary>
public interface ISettingsStore
{
    string? Language { get; set; }

    /// <summary>"light", "dark", or null to follow the system.</summary>
    string? Theme { get; set; }

    bool AutoScan { get; set; }

    /// <summary>The quick note shortcut such as "Ctrl+Alt+N"; null for the default, empty when turned off.</summary>
    string? Hotkey { get; set; }

    /// <summary>One of off, startup, daily (default) or weekly.</summary>
    string UpdateInterval { get; set; }

    bool IncludePrereleases { get; set; }

    string? SkippedVersion { get; set; }

    DateTime? LastUpdateCheckUtc { get; set; }
}
