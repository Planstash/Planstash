using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace Planstash.Desktop.Localization;

/// <summary>XAML: <c>{l10n:Loc Key}</c> shows a resource and follows language changes.</summary>
public sealed class LocExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new ReflectionBinding($"[{key}]") { Source = Localizer.Instance, Mode = BindingMode.OneWay };
}
