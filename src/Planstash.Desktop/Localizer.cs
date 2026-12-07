using System.ComponentModel;
using System.Globalization;
using Avalonia.Data;
using Avalonia.Markup.Xaml;
using Planstash.Core;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop;

/// <summary>
/// The chosen UI language over the .resx resources. To add a language, add Resources/Strings.&lt;code&gt;.resx
/// and list its culture in <see cref="Languages"/>.
/// </summary>
public sealed class Localizer : INotifyPropertyChanged
{
    public static IReadOnlyList<CultureInfo> Languages { get; } =
        [CultureInfo.GetCultureInfo("tr"), CultureInfo.GetCultureInfo("en")];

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
        code ??= CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Languages.FirstOrDefault(c => c.Name == code) ?? CultureInfo.GetCultureInfo("en");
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

/// <summary>XAML: <c>{app:Loc Key}</c> shows a resource and follows language changes.</summary>
public sealed class LocExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new ReflectionBinding($"[{key}]") { Source = Localizer.Instance, Mode = BindingMode.OneWay };
}
