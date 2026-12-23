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
    [InlineData("ru", @"\p{IsCyrillic}")]
    [InlineData("uk", @"\p{IsCyrillic}")]
    [InlineData("hi", @"\p{IsDevanagari}")]
    [InlineData("ja", @"[\p{IsHiragana}\p{IsKatakana}\p{IsCJKUnifiedIdeographs}]")]
    [InlineData("ko", @"\p{IsHangulSyllables}")]
    [InlineData("zh-Hans", @"\p{IsCJKUnifiedIdeographs}")]
    [InlineData("zh-Hant", @"\p{IsCJKUnifiedIdeographs}")]
    public void SentencesAreWrittenInTheirLanguagesScript(string code, string script)
    {
        var neutral = Read(CultureInfo.InvariantCulture);
        foreach (var (key, value) in Read(CultureInfo.GetCultureInfo(code)))
            if (Placeholder().Replace(neutral[key], "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 3)
                Assert.True(Regex.IsMatch(value, script), $"{code}: {key}: {value}");
    }

    [Theory]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("id")]
    [InlineData("it")]
    [InlineData("nl")]
    [InlineData("pl")]
    [InlineData("pt")]
    [InlineData("tr")]
    [InlineData("vi")]
    public void LanguagesInLatinScriptHoldNoCyrillic(string code) =>
        Assert.DoesNotContain(Read(CultureInfo.GetCultureInfo(code)), e => Regex.IsMatch(e.Value, @"\p{IsCyrillic}"));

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
