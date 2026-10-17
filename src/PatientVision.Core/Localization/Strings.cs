using System.Reflection;
using System.Text.Json;

namespace PatientVision.Core.Localization;

/// <summary>
/// UI string catalog. Tables come from shared\i18n\&lt;tag&gt;.json (embedded as i18n.&lt;tag&gt;.json),
/// the same files the Android port reads from its assets. Lookup: current language → English →
/// the caller's fallback → the raw key.
/// </summary>
public static class Strings
{
    private static readonly Dictionary<string, Dictionary<string, string>> Tables = Load();
    private static string _current = "en";

    public static event Action? Changed;

    /// <summary>Language tags that have a catalog, e.g. "en", "ru".</summary>
    public static IReadOnlyCollection<string> Available => Tables.Keys;

    public static string Current
    {
        get => _current;
        set
        {
            var tag = Normalize(value);
            if (tag == _current) return;
            _current = tag;
            Changed?.Invoke();
        }
    }

    public static string S(string key, string? fallback = null)
    {
        if (Tables.TryGetValue(_current, out var t) && t.TryGetValue(key, out var s)) return s;
        if (Tables.TryGetValue("en", out var en) && en.TryGetValue(key, out var e)) return e;
        return fallback ?? key;
    }

    public static string F(string key, string fallback, params object[] args) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, S(key, fallback), args);

    private static string Normalize(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return "en";
        var t = tag.Trim().ToLowerInvariant();
        var dash = t.IndexOfAny(new[] { '-', '_' });
        if (dash > 0) t = t[..dash];
        return Tables.ContainsKey(t) ? t : "en";
    }

    private static Dictionary<string, Dictionary<string, string>> Load()
    {
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var asm = typeof(Strings).Assembly;
        var options = new JsonSerializerOptions { AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip };
        foreach (var name in asm.GetManifestResourceNames())
        {
            if (!name.StartsWith("i18n.", StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal)) continue;
            var tag = name["i18n.".Length..^".json".Length];
            try
            {
                using var stream = asm.GetManifestResourceStream(name)!;
                var table = JsonSerializer.Deserialize<Dictionary<string, string>>(stream, options);
                if (table != null) result[tag] = table;
            }
            catch (JsonException)
            {
                // A broken catalog must never take the monitor down; fall back to keys.
            }
        }
        return result;
    }
}
