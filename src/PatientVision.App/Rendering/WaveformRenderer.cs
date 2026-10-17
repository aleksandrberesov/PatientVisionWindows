using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;
using PatientVision.Core.Waveforms;
using L = PatientVision.App.Rendering.MonitorLayout;
using P = PatientVision.App.Rendering.MonitorPalette;

namespace PatientVision.App.Rendering;

/// <summary>
/// The nine waveform rows (section C of the concept): sweep traces fed from the engine rings,
/// labels, scale numbers, the ECG status line and the CO2 inverse-video label. Each trace is one
/// path geometry per frame, built from the sweep columns (first / min / max / last per pixel).
/// </summary>
public sealed class WaveformRenderer : IDisposable
{
    private readonly WaveRow[] _rows;
    private readonly TraceLayer _layer = new();
    private readonly CanvasStrokeStyle _traceStyle = new()
    {
        LineJoin = CanvasLineJoin.Round,
        StartCap = CanvasCapStyle.Round,
        EndCap = CanvasCapStyle.Round,
    };
    private readonly CanvasStrokeStyle _dashStyle = new()
    {
        DashStyle = CanvasDashStyle.Dash,
        DashCap = CanvasCapStyle.Flat,
    };
    private readonly Dictionary<int, string> _gainText = new();
    private bool _resyncPending;

    public WaveformRenderer()
    {
        var k = L.WaveScales;
        _rows = new[]
        {
            new WaveRow(0, WaveChannel.EcgI, WaveLeadSource.EcgTop, P.Ecg, "", "", false, k[0], "hr"),
            new WaveRow(1, WaveChannel.EcgII, WaveLeadSource.EcgBottom, P.Ecg, "", "", false, k[1], "hr"),
            new WaveRow(2, WaveChannel.Pleth, WaveLeadSource.Fixed, P.Spo2, "wave_pleth", "Pleth", false, k[2], "spo2"),
            new WaveRow(3, WaveChannel.Abp, WaveLeadSource.Fixed, P.Abp, "num_abp", "ABP", false, k[3], "abp"),
            new WaveRow(4, WaveChannel.Cvp, WaveLeadSource.Fixed, P.Cvp, "wave_cvp", "CVP", false, k[4], "cvp"),
            new WaveRow(5, WaveChannel.Pap, WaveLeadSource.Fixed, P.Pap, "num_pap", "PAP", false, k[5], "pap"),
            new WaveRow(6, WaveChannel.Paw, WaveLeadSource.Fixed, P.Paw, "wave_paw", "Paw", true, k[6], "paw"),
            new WaveRow(7, WaveChannel.Flow, WaveLeadSource.Fixed, P.Flow, "wave_flow", "Flow", true, k[7], "flow"),
            new WaveRow(8, WaveChannel.Co2, WaveLeadSource.Fixed, P.Co2, "wave_co2", "CO2", true, k[8], "co2"),
        };
    }

    public IReadOnlyList<WaveRow> Rows => _rows;

    /// <summary>Waves are on hold (frozen / simulation stopped): resync on the next advance.</summary>
    public void Hold() => _resyncPending = true;

    public void Update(IWaveformSource waves, MonitorState state)
    {
        var s = state.Settings;
        if (s.Frozen || !s.Running)
        {
            _resyncPending = true;
            return;
        }

        foreach (var row in _rows)
        {
            var trace = row.Trace;
            var channel = Resolve(row, state);
            if (channel != row.Channel)
            {
                row.Channel = channel;
                trace.Clear();
                row.Paint.Full = true;
                row.LastRingCount = -1;
            }
            var ring = waves.GetRing(channel);
            if (_resyncPending) trace.Resync(ring);

            // A backlog of (nearly) a whole sweep since the last paint, or a ring reset, repaints the row.
            var speed = row.Respiratory ? s.RespSweepPxPerSec : s.CardiacSweepPxPerSec;
            trace.Advance(ring, waves.SampleRate, speed);
            var added = row.LastRingCount < 0 || _resyncPending ? 0 : ring.Count - row.LastRingCount;
            row.Paint.PendingColumns += added * speed / waves.SampleRate;
            if (added < 0 || row.Paint.PendingColumns >= trace.Columns - trace.EraseGapColumns - 2) row.Paint.Full = true;
            row.LastRingCount = ring.Count;
        }
        _resyncPending = false;
    }

    public void Reset()
    {
        foreach (var row in _rows)
        {
            row.Trace.Clear();
            row.Paint.Full = true;
        }
    }

    public void Draw(CanvasDrawingSession ds, MonitorState state, TextCache text)
    {
        DrawSeparators(ds);
        DrawEcgStatusBars(ds, state);
        var gain = (float)state.Settings.EcgGain;
        foreach (var row in _rows)
        {
            if (row.Channel == WaveChannel.Abp && AutoScale(row, state.Abp)) row.Paint.Full = true;
            DrawLabels(ds, row, state, text);
            var flat = (row.IsEcg && state.Ecg.LeadsOff) || (row.Channel == WaveChannel.Pleth && state.Spo2.SensorOff);
            row.Paint.WantMode = flat ? TraceMode.Flat : TraceMode.Trace;
            row.Paint.WantGain = row.IsEcg ? gain : 1f;
        }
        _layer.Draw(ds, _rows, _traceStyle, _dashStyle);
    }

    /// <summary>ABP optimum scale from the current systolic / diastolic (see <see cref="L.AbpScaleStep"/>).</summary>
    private static bool AutoScale(WaveRow row, PressureState p)
    {
        if (!ValueText.IsValid(p.Systolic) || !ValueText.IsValid(p.Diastolic) || p.Systolic <= p.Diastolic) return false;
        var step = L.AbpScaleStep;
        var top = MathF.Ceiling(((float)p.Systolic + L.AbpScaleMargin) / step) * step;
        var bottom = MathF.Max(0f, MathF.Floor(((float)p.Diastolic - L.AbpScaleMargin) / step) * step);
        return row.SetScale(top, bottom);
    }

    private static WaveChannel Resolve(WaveRow row, MonitorState state) => row.LeadSource switch
    {
        WaveLeadSource.EcgTop => WaveChannels.FromLeadToken(state.Ecg.TopLead) ?? WaveChannel.EcgI,
        WaveLeadSource.EcgBottom => WaveChannels.FromLeadToken(state.Ecg.BottomLead) ?? WaveChannel.EcgII,
        _ => row.Channel,
    };

    private static void DrawSeparators(CanvasDrawingSession ds)
    {
        var edges = L.RowEdges;
        for (var i = 1; i < edges.Length; i++)
        {
            var y = edges[i];
            // The ECG I / ECG II separator is weaker in the concept.
            var c = i == 1 ? P.Mix(P.WaveBackground, P.Separator, 0.6f) : P.Separator;
            ds.DrawLine(L.WaveSepX0, y - 1f, L.WaveSepX1, y - 1f, P.SeparatorShadow, 1f);
            ds.DrawLine(L.WaveSepX0, y + 0.5f, L.WaveSepX1, y + 0.5f, c, L.SeparatorWidth);
        }
    }

    private static void DrawEcgStatusBars(CanvasDrawingSession ds, MonitorState state)
    {
        ds.FillRectangle(L.EcgStatusBar1.ToRect(), P.EcgStatusBar);
        ds.FillRectangle(L.EcgStatusBar2.ToRect(), P.EcgStatusBar);
    }

    private void DrawLabels(CanvasDrawingSession ds, WaveRow row, MonitorState state, TextCache text)
    {
        var box = row.Box;
        var labelBaseline = box.Y0 + (row.Index == 0 ? L.WaveLabelBaselineEcg1 : L.WaveLabelBaseline);

        if (row.IsEcg)
        {
            var lead = row.LeadSource == WaveLeadSource.EcgTop ? state.Ecg.TopLead : state.Ecg.BottomLead;
            text.Draw(ds, lead, L.WaveLabel, L.WaveLabelX, labelBaseline, row.Color);
            text.Draw(ds, GainText(state.Settings.EcgGain), L.EcgStatusText, L.EcgGainX, labelBaseline, row.Color);
            if (row.Index == 0)
            {
                var w = text.Draw(ds, Strings.S("ecg_filter_monitor", "Monitor"), L.EcgStatusText, L.EcgFilterX, labelBaseline, row.Color);
                var notchX = Math.Max(L.EcgNotchX, L.EcgFilterX + w + 12f);
                text.Draw(ds, Strings.S("ecg_notch", "Notch 60"), L.EcgStatusText, notchX, labelBaseline, row.Color);
            }
            var calColor = P.Dim(row.Color, 0.8f);
            var y0 = row.ValueToY(0f);
            ds.DrawLine(L.CalBarX, y0, L.CalBarX, y0 + L.CalBarLengthRel * box.Height, calColor, L.CalBarWidth);
            var calBaseline = box.Y0 + (row.Index == 0 ? L.CalTagBaselineEcg1 : L.CalTagBaselineEcg2);
            text.Draw(ds, Strings.S("ecg_cal_1mv", "1 mV"), L.CalTag, L.CalTagX, calBaseline, calColor);
            return;
        }

        var label = row.Channel switch
        {
            WaveChannel.Abp => NumericsRenderer.PressureLabel(state.Abp, "num_abp", "ABP"),
            WaveChannel.Pap => NumericsRenderer.PressureLabel(state.Pap, "num_pap", "PAP"),
            _ => Strings.S(row.LabelKey, row.LabelFallback),
        };
        if (row.Channel == WaveChannel.Co2)
        {
            var lb = L.Co2LabelBox;
            ds.FillRectangle(lb.ToRect(), row.Color);
            var co2Baseline = lb.CenterY + L.Co2WaveLabel.Size * MonitorFonts.CapHeight * 0.5f;
            text.Draw(ds, label, L.Co2WaveLabel, lb.CenterX, co2Baseline, P.Co2LabelText, TextAlign.Center, lb.Width - 4f);
        }
        else
        {
            text.Draw(ds, label, L.WaveLabel, L.WaveLabelX, labelBaseline, row.Color);
        }

        var dim = P.Dim(row.Color, 0.75f);
        var half = L.WaveScale.Size * MonitorFonts.CapHeight * 0.5f;
        if (row.TopText != null)
        {
            var y = Math.Max(row.RelToY(row.TopRel) + half, labelBaseline);
            text.Draw(ds, row.TopText, L.WaveScale, L.ScaleRight, y, dim, TextAlign.Right);
        }
        if (row.BottomText != null)
        {
            var y = Math.Min(row.RelToY(row.BottomRel) + half, box.Y1 - 5f);
            text.Draw(ds, row.BottomText, L.WaveScale, L.ScaleRight, y, dim, TextAlign.Right);
        }
    }

    private string GainText(double gain)
    {
        var key = (int)Math.Round(gain * 100);
        if (_gainText.TryGetValue(key, out var s)) return s;
        s = "x" + (key / 100.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        _gainText[key] = s;
        return s;
    }

    public void Dispose()
    {
        _layer.Dispose();
        _traceStyle.Dispose();
        _dashStyle.Dispose();
    }
}
