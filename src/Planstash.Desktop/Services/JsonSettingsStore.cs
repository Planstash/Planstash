using System.Text.Json;
using Planstash.Core.Configuration;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services;

/// <summary>Preferences in a JSON file next to the catalog.</summary>
public sealed class JsonSettingsStore(string path) : ISettingsStore
{
    private sealed record Data(string? Language = null, string? Theme = null, bool? AutoScan = null);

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
