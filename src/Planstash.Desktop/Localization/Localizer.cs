using System.ComponentModel;
using System.Globalization;
using Planstash.Core.Models;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.Localization;

/// <summary>
/// The chosen UI language over the .resx resources. To add a language, add Resources/Strings.&lt;code&gt;.resx
/// and list its culture in <see cref="Languages"/>.
/// </summary>
public sealed class Localizer : INotifyPropertyChanged
{
    public static IReadOnlyList<CultureInfo> Languages { get; } = new[]
    {
        "de", "en", "es", "fr", "id", "it", "nl", "pl", "pt", "vi", "tr", "ru", "uk", "hi", "ja", "ko", "zh-Hans", "zh-Hant",
    }.Select(CultureInfo.GetCultureInfo).ToList();

    public static Localizer Instance { get; } = new();

    private Localizer() => Strings.Culture = Resolve(null);

    public event PropertyChangedEventHandler? PropertyChanged;

    public CultureInfo Culture
    {
        get => Strings.Culture!;
        set
        {
            if (Equals(Strings.Culture, value)) return;
            Strings.Culture = value;
            // "Item" refreshes every indexer binding, which is what {app:Loc} creates.
            PropertyChanged?.Invoke(this, new("Item"));
            PropertyChanged?.Invoke(this, new(nameof(Culture)));
        }
    }

    public string this[string key] => Strings.ResourceManager.GetString(key, Culture) ?? key;

    /// <summary>The saved choice, else the system language, else English.</summary>
    public static CultureInfo Resolve(string? code)
    {
        // Walk up the parents, so that de-AT finds de and zh-TW finds zh-Hant.
        for (var culture = code is null ? CultureInfo.CurrentUICulture : CultureInfo.GetCultureInfo(code);
             culture.Name.Length > 0;
             culture = culture.Parent)
        {
            if (Languages.FirstOrDefault(c => c.Name == culture.Name) is { } match) return match;
        }

        return CultureInfo.GetCultureInfo("en");
    }

    public static string Format(string format, params object[] args) => string.Format(Strings.Culture, format, args);

    public static string Status(string value) => value switch
    {
        PlanStatus.Open => Strings.Open,
        PlanStatus.InProgress => Strings.InProgress,
        PlanStatus.Closed => Strings.Closed,
        PlanStatus.Cancelled => Strings.Cancelled,
        _ => Strings.Unknown,
    };
}
