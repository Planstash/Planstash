using System.Text.Json;

namespace Planstash.Desktop;

/// <summary>Window preferences, kept next to the catalog.</summary>
public sealed class Settings(string path)
{
    private sealed record Data(string? Language = null, string? Theme = null, bool? AutoScan = null);

    public string? Language
    {
        get => Load().Language;
        set => Save(Load() with { Language = value });
    }

    /// <summary>"light", "dark", or null to follow the system.</summary>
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

    public static Settings Default() =>
        new(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Core.Catalog.DefaultDatabasePath()))!, "settings.json"));
}
