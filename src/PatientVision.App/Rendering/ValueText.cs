using System.Globalization;

namespace PatientVision.App.Rendering;

/// <summary>
/// Allocation-free (after warm-up) number formatting for the numerics: invariant culture, integers
/// for rates and pressures, one decimal for CVP / CCO / temperatures, two for minute volume, and
/// "-?-" for NaN or a sensor-off condition. UI thread only.
/// </summary>
public static class ValueText
{
    public const string Unknown = "-?-";

    private const int MaxEntries = 4096;
    private static readonly Dictionary<long, string> Cache = new();
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private enum Kind : long { Int = 1, F1, F2, Pair, Paren, Clock24, Clock12, MinSec, Count, PairSpace }

    public static bool IsValid(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

    public static string Int(double v) => IsValid(v) ? Get(Kind.Int, Round(v), 0) : Unknown;

    public static string Fixed1(double v) => IsValid(v) ? Get(Kind.F1, (long)Math.Round(v * 10, MidpointRounding.AwayFromZero), 0) : Unknown;

    public static string Fixed2(double v) => IsValid(v) ? Get(Kind.F2, (long)Math.Round(v * 100, MidpointRounding.AwayFromZero), 0) : Unknown;

    /// <summary>"120/80".</summary>
    public static string Pair(double a, double b) => IsValid(a) && IsValid(b) ? Get(Kind.Pair, Round(a), Round(b)) : Unknown;

    /// <summary>"/9" (diastolic part drawn separately, PAP style).</summary>
    public static string SlashInt(double v) => IsValid(v) ? Get(Kind.PairSpace, Round(v), 0) : "/" + Unknown;

    /// <summary>"(85)".</summary>
    public static string Paren(double v) => IsValid(v) ? Get(Kind.Paren, Round(v), 0) : "(" + Unknown + ")";

    /// <summary>Clock: "12:46" (12 h, AM/PM drawn separately) or "13:05" (24 h).</summary>
    public static string Clock(DateTime t, bool use24h) =>
        use24h ? Get(Kind.Clock24, t.Hour, t.Minute) : Get(Kind.Clock12, (t.Hour + 11) % 12 + 1, t.Minute);

    /// <summary>"1:45" countdown from seconds.</summary>
    public static string MinSec(double seconds)
    {
        var s = (long)Math.Ceiling(Math.Max(0, seconds));
        return Get(Kind.MinSec, s / 60, s % 60);
    }

    /// <summary>"+2" badge for additional alarms.</summary>
    public static string PlusCount(int n) => Get(Kind.Count, n, 0);

    private static long Round(double v) => (long)Math.Round(v, MidpointRounding.AwayFromZero);

    private static string Get(Kind kind, long a, long b)
    {
        // a and b are small in practice; fold them into one key (21 bits each, signed).
        var key = ((long)kind << 56) ^ ((a & 0x1FFFFFFF) << 27) ^ (b & 0x7FFFFFF);
        if (Cache.TryGetValue(key, out var s)) return s;
        if (Cache.Count >= MaxEntries) Cache.Clear();
        s = kind switch
        {
            Kind.Int => a.ToString(Inv),
            Kind.F1 => (a / 10.0).ToString("0.0", Inv),
            Kind.F2 => (a / 100.0).ToString("0.00", Inv),
            Kind.Pair => a.ToString(Inv) + "/" + b.ToString(Inv),
            Kind.PairSpace => "/" + a.ToString(Inv),
            Kind.Paren => "(" + a.ToString(Inv) + ")",
            Kind.Clock24 => a.ToString("00", Inv) + ":" + b.ToString("00", Inv),
            Kind.Clock12 => a.ToString(Inv) + ":" + b.ToString("00", Inv),
            Kind.MinSec => a.ToString(Inv) + ":" + b.ToString("00", Inv),
            Kind.Count => "+" + a.ToString(Inv),
            _ => Unknown,
        };
        Cache[key] = s;
        return s;
    }
}
