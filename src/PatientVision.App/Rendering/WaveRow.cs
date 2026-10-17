using PatientVision.Core.Waveforms;
using Windows.UI;

namespace PatientVision.App.Rendering;

/// <summary>Which state value picks an ECG row's lead.</summary>
public enum WaveLeadSource { Fixed, EcgTop, EcgBottom }

/// <summary>
/// One waveform row: its channel, colour, sweep trace and the linear value → y mapping. The mapping
/// is given by two calibration points (value, fraction of the row height from the row top) chosen so
/// the default state lands where the concept draws it; the scale numbers are those two values.
/// </summary>
public sealed class WaveRow
{
    public WaveRow(int index, WaveChannel channel, WaveLeadSource leadSource, Color color, string labelKey,
        string labelFallback, bool respiratory, WaveScale scale, string? paramKey)
    {
        Index = index;
        Channel = channel;
        LeadSource = leadSource;
        Color = color;
        LabelKey = labelKey;
        LabelFallback = labelFallback;
        Respiratory = respiratory;
        TopValue = scale.TopValue;
        TopRel = scale.TopRel;
        BottomValue = scale.BottomValue;
        BottomRel = scale.BottomRel;
        TopText = scale.TopText;
        BottomText = scale.BottomText;
        ParamKey = paramKey;
        Box = MonitorLayout.Row(index);
        Trace = new SweepTrace(MonitorLayout.TraceColumns, MonitorLayout.EraseGapColumns);
    }

    public int Index { get; }

    /// <summary>Channel currently drawn (ECG rows follow the selected lead).</summary>
    public WaveChannel Channel { get; set; }

    public WaveLeadSource LeadSource { get; }

    public Color Color { get; }

    public string LabelKey { get; }

    public string LabelFallback { get; }

    /// <summary>Paw / Flow / CO2 sweep at the respiratory speed.</summary>
    public bool Respiratory { get; }

    public float TopValue { get; private set; }

    public float TopRel { get; }

    public float BottomValue { get; private set; }

    public float BottomRel { get; }

    public string? TopText { get; private set; }

    public string? BottomText { get; private set; }

    /// <summary>Numeric block opened when the row is tapped ("hr", "spo2", ...).</summary>
    public string? ParamKey { get; }

    public Box Box { get; }

    public SweepTrace Trace { get; }

    /// <summary>What of <see cref="Trace"/> is already painted in the trace layer.</summary>
    public RowPaintState Paint { get; } = new();

    /// <summary>Ring sample count at the previous advance (dirty-range tracking).</summary>
    public long LastRingCount { get; set; } = -1;

    public bool IsEcg => LeadSource != WaveLeadSource.Fixed;

    /// <summary>Design-space y of a sample value (ECG values are pre-multiplied by the gain).</summary>
    public float ValueToY(float v)
    {
        var rel = BottomRel + (v - BottomValue) * (TopRel - BottomRel) / (TopValue - BottomValue);
        var y = Box.Y0 + rel * Box.Height;
        return Math.Clamp(y, Box.Y0 + 2f, Box.Y1 - 2f);
    }

    public float RelToY(float rel) => Box.Y0 + rel * Box.Height;

    /// <summary>
    /// Re-label the scale (auto scale): the calibration fractions stay, the values change.
    /// Returns true when the mapping changed (the trace must be repainted).
    /// </summary>
    public bool SetScale(float top, float bottom)
    {
        if (top == TopValue && bottom == BottomValue) return false;
        TopValue = top;
        BottomValue = bottom;
        TopText = ValueText.Int(top);
        BottomText = ValueText.Int(bottom);
        return true;
    }
}
