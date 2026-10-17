using System.Globalization;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;

namespace PatientVision.Core.Alarms;

/// <summary>
/// The yellow high/low limit-alarm pair of one numeric, e.g. "HR 135 &gt; 120" / "SpO2 86 &lt; 90".
/// The value is compared as displayed (rounded to the numeric's resolution), so a numeric showing
/// "120" never alarms against a high limit of 120. Texts are reformatted only when the shown value,
/// the limit, the label or the language changes, which keeps the per-frame path allocation-free.
/// </summary>
internal sealed class LimitAlarm
{
    private readonly string? _labelKey;
    private readonly string _labelFallback;
    private readonly int _decimals;
    private readonly string _format;
    private readonly TextCache _highText = new();
    private readonly TextCache _lowText = new();

    /// <param name="prefix">Code prefix from <see cref="AlarmCodes"/>.</param>
    /// <param name="labelKey">Catalog key of the label, or null when the caller passes a model label.</param>
    /// <param name="decimals">Display resolution of the numeric (0 for HR, 1 for temperatures).</param>
    public LimitAlarm(string prefix, string? labelKey, string labelFallback, string parameter, int decimals)
    {
        High = new AlarmSlot(AlarmCodes.High(prefix), AlarmPriority.Medium, parameter);
        Low = new AlarmSlot(AlarmCodes.Low(prefix), AlarmPriority.Medium, parameter);
        _labelKey = labelKey;
        _labelFallback = labelFallback;
        _decimals = decimals;
        _format = "F" + decimals.ToString(CultureInfo.InvariantCulture);
    }

    public AlarmSlot High { get; }

    public AlarmSlot Low { get; }

    /// <summary>Advance both slots one frame. Returns true when a listed alarm changed.</summary>
    /// <param name="available">The numeric is measured (sensor on, measurement complete, ...).</param>
    /// <param name="immediate">Skip the onset delay (discrete measurements such as NBP).</param>
    /// <param name="label">Label override (e.g. the model's "T1" label); null uses the catalog label.</param>
    public bool Step(in AlarmFrame f, double value, AlarmLimit limit, bool available,
        bool suppressHigh = false, bool suppressLow = false, bool immediate = false, string? label = null)
    {
        var valid = available && limit.Enabled && double.IsFinite(value);
        var shown = valid ? Math.Round(value, _decimals, MidpointRounding.AwayFromZero) : 0;
        var high = valid && shown > limit.High;
        var low = valid && shown < limit.Low;

        if (high) Format(High, _highText, AlarmText.LimitHigh, "{0} {1} > {2}", shown, limit.High, label, f.Relabel);
        if (low) Format(Low, _lowText, AlarmText.LimitLow, "{0} {1} < {2}", shown, limit.Low, label, f.Relabel);

        var delay = immediate ? 0 : f.Delay;
        var changed = High.Step(f, high, suppressHigh, delay);
        changed |= Low.Step(f, low, suppressLow, delay);
        return changed;
    }

    private void Format(AlarmSlot slot, TextCache cache, string key, string fallback, double shown, double limit,
        string? label, bool relabel)
    {
        var name = label ?? (_labelKey is null ? _labelFallback : Strings.S(_labelKey, _labelFallback));
        if (!relabel && shown == cache.Value && limit == cache.Limit && ReferenceEquals(name, cache.Label)) return;
        cache.Value = shown;
        cache.Limit = limit;
        cache.Label = name;
        slot.Text = Strings.F(key, fallback, name,
            shown.ToString(_format, CultureInfo.InvariantCulture),
            limit.ToString(_format, CultureInfo.InvariantCulture));
    }

    /// <summary>Inputs of the last formatted text of one slot.</summary>
    private sealed class TextCache
    {
        public double Value = double.NaN;
        public double Limit = double.NaN;
        public string? Label;
    }
}
