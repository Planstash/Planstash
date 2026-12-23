using System.Text.Json;
using Planstash.Core.Configuration;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services;

/// <summary>Preferences in a JSON file next to the catalog.</summary>
public sealed class JsonSettingsStore(string path) : ISettingsStore
{
    private sealed record Data(
        string? Language = null, string? Theme = null, bool? AutoScan = null, string? UpdateInterval = null,
        bool? IncludePrereleases = null, string? SkippedVersion = null, DateTime? LastUpdateCheckUtc = null,
        string? Hotkey = null, bool? Notifications = null, bool? ShowLog = null);

    public string? Language
    {
        get => Load().Language;
        set => Save(Load() with { Language = value });
    }

    public string? Theme
    {
        get => Load().Theme;
        set => Save(Load() with { Theme = value });
    }

    public bool AutoScan
    {
        get => Load().AutoScan ?? true;
        set => Save(Load() with { AutoScan = value });
    }

    public bool Notifications
    {
        get => Load().Notifications ?? true;
        set => Save(Load() with { Notifications = value });
    }

    public bool ShowLog
    {
        get => Load().ShowLog ?? false;
        set => Save(Load() with { ShowLog = value });
    }

    public string? Hotkey
    {
        get => Load().Hotkey;
        set => Save(Load() with { Hotkey = value });
    }

    public string UpdateInterval
    {
        get => Load().UpdateInterval ?? Planstash.Core.Models.UpdateInterval.Daily;
        set => Save(Load() with { UpdateInterval = value });
    }

    public bool IncludePrereleases
    {
        get => Load().IncludePrereleases ?? false;
        set => Save(Load() with { IncludePrereleases = value });
    }

    public string? SkippedVersion
    {
        get => Load().SkippedVersion;
        set => Save(Load() with { SkippedVersion = value });
    }

    public DateTime? LastUpdateCheckUtc
    {
        get => Load().LastUpdateCheckUtc;
        set => Save(Load() with { LastUpdateCheckUtc = value });
    }

    private Data Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Data>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    private void Save(Data data)
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(data));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The choice still applies to this session.
        }
    }

    public static JsonSettingsStore Default() =>
        new(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(PlanstashPaths.DefaultDatabasePath()))!, "settings.json"));
}
