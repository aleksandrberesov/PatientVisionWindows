using System.Globalization;
using System.Text.Json;

namespace PatientVision.Core.Network;

/// <summary>
/// Lenient field readers shared by every decoder: a missing key and a JSON <c>null</c> are the same ("absent"),
/// numbers may arrive as invariant-culture numeric strings, booleans as <c>"true"</c>/<c>"false"</c>/<c>1</c>/<c>0</c>,
/// non-finite numbers read as absent, and a value of the wrong kind reads as absent rather than failing the frame.
/// </summary>
internal static class JsonFields
{
    public static bool TryGet(JsonElement obj, string key, out JsonElement value)
    {
        if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out value) &&
            value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
        {
            return true;
        }
        value = default;
        return false;
    }

    public static JsonElement? Obj(JsonElement obj, string key) =>
        TryGet(obj, key, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    public static string? Str(JsonElement obj, string key) => TryGet(obj, key, out var v) ? AsString(v) : null;

    public static double? Num(JsonElement obj, string key) => TryGet(obj, key, out var v) ? AsNumber(v) : null;

    public static double? Num(JsonElement obj, string parent, string key) =>
        Obj(obj, parent) is { } p ? Num(p, key) : null;

    public static int? Int(JsonElement obj, string key) => ToInt(Num(obj, key));

    public static int? Int(JsonElement obj, string parent, string key) => ToInt(Num(obj, parent, key));

    public static long? Long(JsonElement obj, string key)
    {
        if (!TryGet(obj, key, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l)) return l;
        return AsNumber(v) is { } d && d is >= long.MinValue and <= long.MaxValue ? (long)Math.Round(d) : null;
    }

    public static bool? Bool(JsonElement obj, string key) => TryGet(obj, key, out var v) ? AsBool(v) : null;

    public static double? NumAt(JsonElement obj, string key, int index)
    {
        if (!TryGet(obj, key, out var arr) || arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() <= index) return null;
        return AsNumber(arr[index]);
    }

    public static IReadOnlyList<string>? StrList(JsonElement obj, string key)
    {
        if (!TryGet(obj, key, out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
        var list = new List<string>(arr.GetArrayLength());
        foreach (var item in arr.EnumerateArray())
        {
            if (AsString(item) is { } s) list.Add(s);
        }
        return list;
    }

    public static IReadOnlyList<int>? IntList(JsonElement obj, string key)
    {
        if (!TryGet(obj, key, out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
        var list = new List<int>(arr.GetArrayLength());
        foreach (var item in arr.EnumerateArray())
        {
            if (ToInt(AsNumber(item)) is { } i) list.Add(i);
        }
        return list;
    }

    /// <summary>Object of scalars → string map; non-string values keep their JSON text (CardioSimulator rule).</summary>
    public static Dictionary<string, string>? StrMap(JsonElement obj, string key)
    {
        if (Obj(obj, key) is not { } o) return null;
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in o.EnumerateObject())
        {
            map[p.Name] = AsString(p.Value) ?? (p.Value.ValueKind == JsonValueKind.Null ? string.Empty : p.Value.GetRawText());
        }
        return map;
    }

    public static Dictionary<string, double>? NumMap(JsonElement obj, string key)
    {
        if (Obj(obj, key) is not { } o) return null;
        var map = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var p in o.EnumerateObject())
        {
            if (AsNumber(p.Value) is { } d) map[p.Name] = d;
        }
        return map;
    }

    public static string? AsString(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString(),
        JsonValueKind.Number => v.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null,
    };

    public static double? AsNumber(JsonElement v)
    {
        double d;
        switch (v.ValueKind)
        {
            case JsonValueKind.Number:
                if (!v.TryGetDouble(out d)) return null;
                break;
            case JsonValueKind.String:
                if (!double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return null;
                break;
            default:
                return null;
        }
        return double.IsFinite(d) ? d : null;
    }

    public static bool? AsBool(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => v.TryGetDouble(out var d) ? d != 0 : null,
        JsonValueKind.String => v.GetString()?.Trim().ToLowerInvariant() switch
        {
            "true" or "1" or "yes" or "on" => true,
            "false" or "0" or "no" or "off" => false,
            _ => null,
        },
        _ => null,
    };

    public static int? ToInt(double? d) =>
        d is { } x && x is >= int.MinValue and <= int.MaxValue ? (int)Math.Round(x, MidpointRounding.AwayFromZero) : null;
}
