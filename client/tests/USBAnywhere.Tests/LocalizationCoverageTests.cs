using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using USBAnywhere.Services;
using Xunit;

namespace USBAnywhere.Tests;

/// <summary>
/// Guards the 15-language UI rollout: every language must have every key of the English table,
/// no empty values and the same {n} placeholders, so no string silently falls back to English.
/// </summary>
public class LocalizationCoverageTests
{
    private static readonly LocalizationService Loc = new();

    private static readonly string[] RequiredLanguages =
    {
        "es", "en", "zh-CN", "ja", "ko", "de", "fr", "pt", "hi", "ar", "ru", "it", "id", "tr", "pl"
    };

    public static TheoryData<string> Languages()
    {
        var data = new TheoryData<string>();
        foreach (var lang in RequiredLanguages) data.Add(lang);
        return data;
    }

    private static IReadOnlyDictionary<string, string> English => Loc.GetLanguageTable("en")!;

    private static string[] Placeholders(string text) =>
        Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Distinct().OrderBy(v => v).ToArray();

    [Fact]
    public void SupportedLanguages_AreExactlyTheRequiredFifteen()
    {
        Assert.Equal(RequiredLanguages.OrderBy(l => l), LocalizationService.SupportedLanguages.OrderBy(l => l));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Language_HasExactlyTheEnglishKeys(string lang)
    {
        var table = Loc.GetLanguageTable(lang);
        Assert.NotNull(table);
        var missing = English.Keys.Except(table!.Keys).OrderBy(k => k).ToList();
        var extra = table.Keys.Except(English.Keys).OrderBy(k => k).ToList();
        Assert.True(missing.Count == 0, $"{lang} is missing: {string.Join(", ", missing)}");
        Assert.True(extra.Count == 0, $"{lang} has unknown keys: {string.Join(", ", extra)}");
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Language_ValuesAreNonEmptyAndKeepPlaceholders(string lang)
    {
        var table = Loc.GetLanguageTable(lang)!;
        foreach (var (key, english) in English)
        {
            Assert.True(table.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"{lang}:{key} is empty");
            Assert.True(Placeholders(english).SequenceEqual(Placeholders(value!)), $"{lang}:{key} placeholders differ from English");
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Language_IsActuallyTranslated(string lang)
    {
        if (lang == "en") return;
        var table = Loc.GetLanguageTable(lang)!;
        int translated = English.Count(kv => table[kv.Key] != kv.Value);
        Assert.True(translated * 2 > English.Count, $"{lang}: only {translated}/{English.Count} strings differ from English");
    }

    [Theory]
    [InlineData("es-ES", "es")]
    [InlineData("en-US", "en")]
    [InlineData("pt-BR", "pt")]
    [InlineData("zh-Hans", "zh-CN")]
    [InlineData("zh_TW", "zh-CN")]
    [InlineData("ZH-cn", "zh-CN")]
    [InlineData("ar-SA", "ar")]
    [InlineData("in-ID", "id")]
    [InlineData("tr", "tr")]
    [InlineData("nl-NL", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeLanguage_MapsCultureNames(string? culture, string expected)
    {
        Assert.Equal(expected, LocalizationService.NormalizeLanguage(culture));
    }

    [Fact]
    public void Arabic_IsRightToLeft_OthersAreNot()
    {
        Assert.True(LocalizationService.IsRightToLeft("ar"));
        Assert.Equal(System.Windows.FlowDirection.RightToLeft, LocalizationService.GetFlowDirection("ar"));
        foreach (var lang in RequiredLanguages.Where(l => l != "ar"))
        {
            Assert.Equal(System.Windows.FlowDirection.LeftToRight, LocalizationService.GetFlowDirection(lang));
        }
    }

    [Fact]
    public void LanguageButton_TogglesBetweenEnglishAndSystem()
    {
        string system = LocalizationService.DetectSystemLanguage();
        Assert.Contains(system, RequiredLanguages);
        Assert.Equal(system, LocalizationService.ToggleLanguage("en"));
        Assert.Equal("en", LocalizationService.ToggleLanguage("de"));
        Assert.Equal("en", LocalizationService.ToggleLanguage(system == "en" ? "ar" : system));
    }

    [Fact]
    public void ResolveLanguage_FallsBackToSystemForUnknownValues()
    {
        Assert.Equal("ja", LocalizationService.ResolveLanguage("ja"));
        Assert.Equal(LocalizationService.DetectSystemLanguage(), LocalizationService.ResolveLanguage("xx"));
        Assert.Equal(LocalizationService.DetectSystemLanguage(), LocalizationService.ResolveLanguage(null));
    }

    [Fact]
    public void LanguageBadge_ShowsPrimaryCode()
    {
        Assert.Equal("🌐 ZH", LocalizationService.GetLanguageBadge("zh-CN"));
        Assert.Equal("🌐 AR", LocalizationService.GetLanguageBadge("ar"));
    }

    [Fact]
    public void LanguageMenuItems_CoversAll15SupportedLanguages()
    {
        Assert.Equal(LocalizationService.SupportedLanguages.Length, LocalizationService.LanguageMenuItems.Length);
        foreach (var lang in LocalizationService.SupportedLanguages)
        {
            Assert.Contains(LocalizationService.LanguageMenuItems,
                item => item.Code == lang && !string.IsNullOrWhiteSpace(item.NativeName));
        }
        Assert.Equal(
            string.Equals(LocalizationService.DetectSystemLanguage(), "en", StringComparison.OrdinalIgnoreCase),
            LocalizationService.IsSystemEnglish());
    }
}
