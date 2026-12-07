using System.Text.Json;

namespace Planstash.Desktop;

/// <summary>Window preferences, kept next to the catalog.</summary>
public sealed class Settings(string path)
{
    private sealed record Data(string? Language);

    public string? Language
    {
        get
        {
            try
            {
                return JsonSerializer.Deserialize<Data>(File.ReadAllText(path))?.Language;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                return null;
            }
        }
        set
        {
            try
            {
                File.WriteAllText(path, JsonSerializer.Serialize(new Data(value)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The choice still applies to this session.
            }
        }
    }

    public static Settings Default() =>
        new(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Core.Catalog.DefaultDatabasePath()))!, "settings.json"));
}
