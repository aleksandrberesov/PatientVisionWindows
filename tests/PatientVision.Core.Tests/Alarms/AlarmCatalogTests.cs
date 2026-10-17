using System.Reflection;
using System.Text.Json;
using PatientVision.Core.Alarms;
using PatientVision.Core.Localization;
using PatientVision.Core.Simulation;

namespace PatientVision.Core.Tests.Alarms;

/// <summary>Every alarm and preset string key exists in both shipped catalogs.</summary>
public sealed class AlarmCatalogTests
{
    public static TheoryData<string> Keys()
    {
        var data = new TheoryData<string>();
        foreach (var f in typeof(AlarmText).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (f.IsLiteral && f.GetRawConstantValue() is string key) data.Add(key);
        }
        foreach (var p in SimulationPresets.All) data.Add(p.NameKey);
        return data;
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void KeyIsTranslated(string key)
    {
        foreach (var tag in new[] { "en", "ru" })
        {
            var table = Load(tag);
            Assert.True(table.TryGetValue(key, out var text), $"{tag}.json lacks '{key}'");
            Assert.False(string.IsNullOrWhiteSpace(text));
        }
    }

    [Fact]
    public void LimitFormatsKeepTheirPlaceholders()
    {
        foreach (var tag in new[] { "en", "ru" })
        {
            var table = Load(tag);
            foreach (var key in new[] { "alarm_limit_high", "alarm_limit_low" })
            {
                Assert.Contains("{0}", table[key]);
                Assert.Contains("{1}", table[key]);
                Assert.Contains("{2}", table[key]);
            }
        }
    }

    private static Dictionary<string, string> Load(string tag)
    {
        using var stream = typeof(Strings).Assembly.GetManifestResourceStream($"i18n.{tag}.json");
        Assert.NotNull(stream);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }
}
