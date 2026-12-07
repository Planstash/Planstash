using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Tests;

public sealed partial class LocalizationTests
{
    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    private static Dictionary<string, string> Read(CultureInfo culture) =>
        Strings.ResourceManager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!
            .Cast<DictionaryEntry>()
            .ToDictionary(e => (string)e.Key, e => (string)e.Value!);

    private static IEnumerable<string> Placeholders(string value) => Placeholder().Matches(value).Select(m => m.Value).Order();

    [Fact]
    public void EveryLanguageTranslatesEveryKeyWithTheSamePlaceholders()
    {
        var neutral = Read(CultureInfo.InvariantCulture);
        foreach (var culture in Localizer.Languages.Where(c => c.Name != "en"))
        {
            var translated = Read(culture);
            Assert.Equal(neutral.Keys.Order(), translated.Keys.Order());
            foreach (var (key, value) in neutral)
                Assert.Equal(Placeholders(value), Placeholders(translated[key]));
        }
    }

    [Theory]
    [InlineData("de-AT", "de")]
    [InlineData("pt-BR", "pt")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("zh-TW", "zh-Hant")]
    [InlineData("tr", "tr")]
    [InlineData("sv-SE", "en")]
    public void ARegionalCultureResolvesToItsLanguage(string code, string expected) =>
        Assert.Equal(expected, Localizer.Resolve(code).Name);
}
