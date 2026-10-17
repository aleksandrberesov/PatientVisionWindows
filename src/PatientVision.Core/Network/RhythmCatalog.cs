using System.Globalization;

namespace PatientVision.Core.Network;

/// <summary>One row of CardioSimulator's <c>manifest.txt</c>.</summary>
public sealed record RhythmCatalogEntry(string Pathology, string? Title, string? Name, string? Group, IReadOnlyList<string> Acronyms);

/// <summary>
/// The rhythm catalogue a CardioSimulator client uploads as <c>manifest.txt</c> (header <c>key:value</c> lines, a blank
/// line, then one <c>pathology:&lt;id&gt;;leads:&lt;n&gt;;title:…;acronym:&lt;csv&gt;…</c> row per rhythm). Used to show a
/// title for a played rhythm and to pick a synthetic rhythm by acronym when its samples never arrived. Immutable.
/// </summary>
public sealed class RhythmCatalog
{
    public static readonly RhythmCatalog Empty = new(new Dictionary<string, RhythmCatalogEntry>(), RecordedRhythm.BaselineAdc);

    private readonly IReadOnlyDictionary<string, RhythmCatalogEntry> _entries;

    private RhythmCatalog(IReadOnlyDictionary<string, RhythmCatalogEntry> entries, int baseline)
    {
        _entries = entries;
        Baseline = baseline;
    }

    /// <summary>The manifest's <c>baseline</c> header (1024 for every known dataset).</summary>
    public int Baseline { get; }

    public int Count => _entries.Count;

    public bool TryGet(string pathology, out RhythmCatalogEntry entry) =>
        _entries.TryGetValue(pathology, out entry!);

    /// <summary>Parses manifest text leniently: malformed rows are skipped, never fatal.</summary>
    public static RhythmCatalog Parse(string text)
    {
        var entries = new Dictionary<string, RhythmCatalogEntry>(StringComparer.OrdinalIgnoreCase);
        var baseline = RecordedRhythm.BaselineAdc;
        foreach (var raw in (text ?? string.Empty).Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (!line.StartsWith("pathology:", StringComparison.OrdinalIgnoreCase))
            {
                if (line.StartsWith("baseline:", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(line["baseline:".Length..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var b))
                {
                    baseline = b;
                }
                continue;
            }

            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in line.Split(';'))
            {
                var colon = part.IndexOf(':');
                if (colon > 0) fields[part[..colon].Trim()] = part[(colon + 1)..].Trim();
            }
            if (!fields.TryGetValue("pathology", out var id) || id.Length == 0) continue;
            var acronyms = fields.TryGetValue("acronym", out var csv)
                ? csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : Array.Empty<string>();
            entries[id] = new RhythmCatalogEntry(id, Get(fields, "title"), Get(fields, "name"), Get(fields, "group"), acronyms);
        }
        return new RhythmCatalog(entries, baseline);
    }

    private static string? Get(Dictionary<string, string> fields, string key) =>
        fields.TryGetValue(key, out var v) && v.Length > 0 ? v : null;
}
