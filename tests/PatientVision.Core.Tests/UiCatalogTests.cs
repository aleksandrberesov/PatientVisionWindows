using System.Text.Json;
using System.Text.RegularExpressions;
using PatientVision.Core.Localization;

namespace PatientVision.Core.Tests;

/// <summary>The setup / traffic-log / SmartKey strings (setup_*, net_setup_*, log_*, pref_*, common_*, sk_*) exist in every
/// shipped language with the same format placeholders.</summary>
public sealed class UiCatalogTests
{
    private static readonly string[] Prefixes = { "setup_", "net_setup_", "log_", "pref_", "common_", "sk_" };

    private static Dictionary<string, string> Table(string tag)
    {
        using var stream = typeof(Strings).Assembly.GetManifestResourceStream($"i18n.{tag}.json");
        Assert.NotNull(stream);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream!)!;
    }

    private static IEnumerable<string> UiKeys(Dictionary<string, string> table) =>
        table.Keys.Where(k => Prefixes.Any(p => k.StartsWith(p, StringComparison.Ordinal)));

    private static string[] Placeholders(string s) =>
        Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Distinct().Order().ToArray();

    [Fact]
    public void RussianHasEveryUiKeyWithTheSamePlaceholders()
    {
        var en = Table("en");
        var ru = Table("ru");
        Assert.NotEmpty(UiKeys(en));
        foreach (var key in UiKeys(en))
        {
            Assert.True(ru.TryGetValue(key, out var text), $"ru.json lacks {key}");
            Assert.False(string.IsNullOrWhiteSpace(text), $"ru.json has an empty {key}");
            Assert.Equal(Placeholders(en[key]), Placeholders(text!));
        }
    }

    [Fact]
    public void RussianHasNoUiKeyMissingFromEnglish()
    {
        var en = Table("en");
        foreach (var key in UiKeys(Table("ru")))
        {
            Assert.True(en.ContainsKey(key), $"en.json lacks {key}");
        }
    }

    [Fact]
    public void RussianIsAnAvailableLanguage()
    {
        Assert.Contains("ru", Strings.Available);
        Assert.Contains("en", Strings.Available);
    }
}
