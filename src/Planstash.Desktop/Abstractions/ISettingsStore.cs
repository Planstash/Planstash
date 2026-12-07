namespace Planstash.Desktop.Abstractions;

/// <summary>Window preferences.</summary>
public interface ISettingsStore
{
    string? Language { get; set; }

    /// <summary>"light", "dark", or null to follow the system.</summary>
    string? Theme { get; set; }

    bool AutoScan { get; set; }
}
