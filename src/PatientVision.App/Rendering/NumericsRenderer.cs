using System.Globalization;
using Microsoft.Graphics.Canvas;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;
using Windows.UI;
using L = PatientVision.App.Rendering.MonitorLayout;
using P = PatientVision.App.Rendering.MonitorPalette;
using V = PatientVision.App.Rendering.ValueText;

namespace PatientVision.App.Rendering;

/// <summary>
/// Right numerics column (section D): HR, SpO2, ABP, CVP, PAP, Paw, Flow, CO2, CCO and NBP blocks
/// with labels, units, alarm limits (high above low, dimmed) and the 1 Hz alarm highlight.
/// </summary>
public sealed class NumericsRenderer
{
    private readonly Dictionary<(string Lang, int Minutes), string> _intervalText = new();

    public void Draw(CanvasDrawingSession ds, MonitorState s, TextCache text, AlarmVisuals alarms, bool use24h)
    {
        DrawSeparators(ds);
        DrawHr(ds, s, text, alarms);
        DrawSpo2(ds, s, text, alarms);
        DrawAbp(ds, s, text, alarms);
        DrawCvp(ds, s, text, alarms);
        DrawPap(ds, s, text, alarms);
        DrawPaw(ds, s, text, alarms);
        DrawFlow(ds, s, text, alarms);
        DrawCo2(ds, s, text, alarms);
        DrawCco(ds, s, text, alarms);
        DrawNbp(ds, s, text, alarms, use24h);
    }

    private static void DrawSeparators(CanvasDrawingSession ds)
    {
        var edges = L.RowEdges;
        for (var i = 2; i < edges.Length; i++) Separator(ds, edges[i]);
        Separator(ds, L.CcoBlock.Y1);
        ds.FillRectangle(L.AccentLine.ToRect(), P.AccentLine);
    }

    private static void Separator(CanvasDrawingSession ds, float y)
    {
        ds.DrawLine(L.NumSepX0, y - 1f, L.NumSepX1, y - 1f, P.SeparatorShadow, 1f);
        ds.DrawLine(L.NumSepX0, y + 0.5f, L.NumSepX1, y + 0.5f, P.Separator, L.SeparatorWidth);
    }

    // ------------------------------------------------------------------------------- blocks

    private static void DrawHr(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a)
    {
        var c = P.Ecg;
        t.Draw(ds, Strings.S("num_ecg", "ECG"), L.BlockLabel, L.NumLabelX, L.HrLabelBaseline, c);
        t.Draw(ds, Strings.S("unit_bpm", "bpm"), L.BlockUnit, L.NumLabelX, L.HrUnitBaseline, P.Dim(c));
        Limits(ds, t, s.Limits.Hr, L.HrLimitBaseline, c, false);
        var hr = s.Ecg.LeadsOff ? V.Unknown : V.Int(s.Ecg.HeartRate);
        Value(ds, t, a, AlarmParam.Hr, hr, L.HrValue, L.HrValueX, L.HrValueBaseline, c, L.NumRight - L.HrValueX);

        t.Draw(ds, Strings.S("num_pvc", "PVC"), L.PvcLabel, L.PvcLabelRight, L.PvcBaseline, P.Dim(c, 0.8f), TextAlign.Right);
        var pvc = s.Ecg.LeadsOff ? V.Unknown : V.Int(s.Ecg.PvcPerMin);
        Value(ds, t, a, AlarmParam.Pvc, pvc, L.PvcValue, L.PvcValueX, L.PvcBaseline, P.Dim(c, 0.82f), 90f);
    }

    private static void DrawSpo2(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a)
    {
        var c = P.Spo2;
        var b = L.Spo2Block;
        Header(ds, t, b, Strings.S("num_spo2", "SpO2"), Strings.S("unit_percent", "%"), c);
        Limits(ds, t, s.Limits.Spo2, L.Spo2LimitBaseline, c, false);
        var off = s.Spo2.SensorOff;
        Value(ds, t, a, AlarmParam.Spo2, off ? V.Unknown : V.Int(s.Spo2.Spo2), L.Spo2Value, L.ValueX, L.Spo2ValueBaseline, c, L.PerfusionBar.X0 - 10f - L.ValueX);

        // Perfusion bar: outline, fill from the bottom, ticks on the right.
        var bar = L.PerfusionBar;
        var fill = off ? 0f : (float)Math.Clamp(s.Spo2.PerfusionIndex / 1.4, 0, 1);
        ds.FillRectangle(bar.ToRect(), P.Dim(c, 0.28f));
        var fh = bar.Height * fill;
        if (fh > 0.5f) ds.FillRectangle(bar.X0, bar.Y1 - fh, bar.Width, fh, P.Dim(c, 0.85f));
        ds.DrawRectangle(bar.ToRect(), c, 1.2f);
        for (var i = 0; i <= 4; i++)
        {
            var y = bar.Y0 + bar.Height * i / 4f;
            ds.DrawLine(bar.X1 + 1f, y, bar.X1 + (i % 2 == 0 ? 7f : 4f), y, P.Dim(c, 0.8f), 1.4f);
        }
        t.Draw(ds, Strings.S("num_pr", "PR"), L.PerfTick, L.PerfTickX + 6f, bar.Y0 + 14f, P.Dim(c), TextAlign.Left);
        t.Draw(ds, Strings.S("num_perf", "Perf"), L.PerfTick, L.PerfTickX + 6f, bar.Y1 - 4f, P.Dim(c), TextAlign.Left);

        t.Draw(ds, off ? V.Unknown : V.Int(s.Spo2.PulseRate), L.PulseValue, L.PulseX, L.PulseBaseline, c, TextAlign.InkLeft);
        t.Draw(ds, off ? V.Unknown : V.Fixed1(s.Spo2.PerfusionIndex), L.PerfValue, L.PerfValueX, L.PerfValueBaseline, c, TextAlign.InkLeft);
    }

    private static void DrawAbp(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a)
    {
        var c = P.Abp;
        var p = s.Abp;
        Header(ds, t, L.AbpBlock, PressureLabel(p, "num_abp", "ABP"), Strings.S("unit_mmhg", "mmHg"), c);
        Limits(ds, t, s.Limits.AbpSys, L.AbpLimitBaseline, c, false);
        var ok = p.Zeroed;
        Value(ds, t, a, AlarmParam.Abp, ok ? V.Pair(p.Systolic, p.Diastolic) : V.Unknown, L.AbpValue, L.AbpValueX, L.AbpValueBaseline, c, L.SideLimitsRight - 30f - L.AbpValueX);
        if (ok) t.Draw(ds, V.Paren(p.MeanOrComputed), L.MeanValue, L.AbpMeanRight, L.AbpMeanBaseline, c, TextAlign.InkRight);
        SideLimits(ds, t, s.Limits.AbpDia, s.Limits.AbpMean, L.AbpSideBaselines, L.SideLimitsRight, c);
    }

    private static void DrawCvp(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a)
    {
        var c = P.Cvp;
        Header(ds, t, L.CvpBlock, Strings.S("num_cvp", "CVP"), Strings.S("unit_mmhg", "mmHg"), c);
        Limits(ds, t, s.Limits.Cvp, L.CvpLimitBaseline, c, false);
        Value(ds, t, a, AlarmParam.Cvp, V.Fixed1(s.Cvp), L.CvpValue, L.ValueX, L.CvpValueBaseline, c, L.NumRight - L.ValueX);
    }

    private static void DrawPap(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a)
    {
        var c = P.Pap;
        var p = s.Pap;
        Header(ds, t, L.PapBlock, PressureLabel(p, "num_pap", "PAP"), Strings.S("unit_mmhg", "mmHg"), c);
        t.Draw(ds, Strings.S("num_sys", "Sys"), L.ColumnHeading, L.PapHeadSysX, L.PapHeadBaseline, P.Dim(c));
        t.Draw(ds, Strings.S("num_dia", "Dia"), L.ColumnHeading, L.PapHeadDiaX, L.PapHeadBaseline, P.Dim(c));
        Limits(ds, t, s.Limits.PapSys, L.PapLimitBaseline, c, false);
        if (p.Zeroed)
        {
            var sysRight = Value(ds, t, a, AlarmParam.Pap, V.Int(p.Systolic), L.PapValue, L.PapSysX, L.PapValueBaseline, c, 110f);
            var diaX = Math.Max(L.PapDiaX, sysRight + 12f);
            t.Draw(ds, V.SlashInt(p.Diastolic), L.PapValue, diaX, L.PapValueBaseline, c, TextAlign.InkLeft);
            t.Draw(ds, V.Paren(p.MeanOrComputed), L.PapMean, L.PapMeanX, L.PapMeanBaseline, c, TextAlign.InkLeft);
        }
        else
        {
            Value(ds, t, a, AlarmParam.Pap, V.Unknown, L.PapValue, L.PapSysX, L.PapValueBaseline, c, 150f);
        }
        SideLimits(ds, t, s.Limits.PapDia, s.Limits.PapMean, L.PapSideBaselines, L.SideLimitsRight, c);
    }

    private static void DrawPaw(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a)
    {
        var c = P.Paw;
        var v = s.Ventilation;
        Header(ds, t, L.PawBlock, Strings.S("num_paw", "Paw"), Strings.S("unit_cmh2o", "cmH2O"), c);
        var dim = P.Dim(c);
        t.Draw(ds, Strings.S("paw_pip", "PIP"), L.Prefix, L.PawAX - L.PrefixGap, L.PawRow1Baseline, dim, TextAlign.Right);
        Value(ds, t, a, AlarmParam.Paw, V.Int(v.Pip), L.PawValue, L.PawAX, L.PawRow1Baseline, c, 80f);
        t.Draw(ds, Strings.S("paw_pmean", "Pmean"), L.Prefix, L.PawBX - L.PrefixGap, L.PawRow1Baseline, dim, TextAlign.Right);
        t.Draw(ds, V.Int(v.Pmean), L.PawValue, L.PawBX, L.PawRow1Baseline, c, TextAlign.InkLeft);
        t.Draw(ds, Strings.S("paw_peep", "PEEP"), L.Prefix, L.PawAX - L.PrefixGap, L.PawRow2Baseline, dim, TextAlign.Right);
        t.Draw(ds, V.Int(v.Peep), L.PawValue, L.PawAX, L.PawRow2Baseline, c, TextAlign.InkLeft);
    }

    private static void DrawFlow(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a)
    {
        var c = P.Flow;
        var v = s.Ventilation;
        Header(ds, t, L.FlowBlock, Strings.S("num_flow", "Flow"), Strings.S("unit_lmin", "l/min"), c);
        FlowRow(ds, t, a, false, L.FlowRow1Baseline, V.Int(v.RrSet), V.Int(v.TvSet), V.Fixed2(v.MvSet), c);
        FlowRow(ds, t, a, true, L.FlowRow2Baseline, V.Int(v.RrMeasured), V.Int(v.TvMeasured), V.Fixed2(v.MvMeasured), c);
    }

    /// <summary>One RR / TV / MV row; the measured row's MV carries the Flow alarm highlight.</summary>
    private static void FlowRow(CanvasDrawingSession ds, TextCache t, AlarmVisuals a, bool measured, float baseline,
        string rr, string tv, string mv, Color c)
    {
        var dim = P.Dim(c);
        var pb = baseline - L.FlowPrefixRaise;
        t.Draw(ds, Strings.S("flow_rr", "RR"), L.Prefix, L.FlowPrefixRight[0], pb, dim, TextAlign.Right);
        t.Draw(ds, Strings.S("flow_tv", "TV"), L.Prefix, L.FlowPrefixRight[1], pb, dim, TextAlign.Right);
        t.Draw(ds, Strings.S("flow_mv", "MV"), L.Prefix, L.FlowPrefixRight[2], pb, dim, TextAlign.Right);
        t.Draw(ds, rr, L.FlowValue, L.FlowValueX[0], baseline, c, TextAlign.InkLeft);
        t.Draw(ds, tv, L.FlowValue, L.FlowValueX[1], baseline, c, TextAlign.InkLeft);
        if (measured) Value(ds, t, a, AlarmParam.Flow, mv, L.FlowValue, L.FlowValueX[2], baseline, c, L.NumRight - L.FlowValueX[2]);
        else t.Draw(ds, mv, L.FlowValue, L.FlowValueX[2], baseline, c, TextAlign.InkLeft);
    }

    private static void DrawCo2(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a)
    {
        var c = P.Co2;
        var v = s.Co2;
        t.Draw(ds, Strings.S("num_etco2", "etCO2"), L.BlockLabel, L.NumLabelX, L.Co2LabelBaseline, c);
        t.Draw(ds, Strings.S("unit_mmhg", "mmHg"), L.BlockUnit, L.NumLabelX, L.Co2UnitBaseline, P.Dim(c));
        Limits(ds, t, s.Limits.EtCo2, L.Co2LimitBaseline, c, false);
        Value(ds, t, a, AlarmParam.Co2, V.Int(v.EtCo2), L.Co2Value, L.Co2ValueX, L.Co2ValueBaseline, c, L.Co2SubLabelRight - 50f - L.Co2ValueX);
        t.Draw(ds, Strings.S("co2_awrr", "awRR"), L.Co2SubLabel, L.Co2SubLabelRight, L.AwRrBaseline, P.Dim(c), TextAlign.Right);
        t.Draw(ds, V.Int(v.AwRr), L.Co2SubValue, L.Co2SubValueX, L.AwRrBaseline, c, TextAlign.InkLeft);
        t.Draw(ds, Strings.S("co2_imco2", "imCO2"), L.Co2SubLabel, L.Co2SubLabelRight, L.ImCo2Baseline, P.Dim(c), TextAlign.Right);
        t.Draw(ds, V.Int(v.ImCo2), L.Co2SubValue, L.Co2SubValueX, L.ImCo2Baseline, c, TextAlign.InkLeft);
    }

    private static void DrawCco(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a)
    {
        var c = P.Cco;
        var v = s.CardiacOutput;
        Header(ds, t, L.CcoBlock, Strings.S("num_cco", "CCO"), Strings.S("unit_lmin", "l/min"), c);
        Limits(ds, t, s.Limits.Cco, L.CcoLimitBaseline, c, true);
        Value(ds, t, a, AlarmParam.Cco, V.Fixed1(v.Cco), L.CcoValue, L.CcoValueX, L.CcoValueBaseline, c, L.CcoTableLabelX - 6f - L.CcoValueX);
        var dim = P.Dim(c);
        TableRow(ds, t, Strings.S("cco_cci", "CCI"), V.Fixed1(v.Cci), L.CcoTableBaselines[0], dim, c);
        TableRow(ds, t, Strings.S("cco_sv", "SV"), V.Int(v.Sv), L.CcoTableBaselines[1], dim, c);
        TableRow(ds, t, Strings.S("cco_svr", "SVR"), V.Int(v.Svr), L.CcoTableBaselines[2], dim, c);
    }

    private static void TableRow(CanvasDrawingSession ds, TextCache t, string label, string value, float baseline, Color dim, Color c)
    {
        t.Draw(ds, label, L.CcoTable, L.CcoTableLabelX, baseline, dim);
        t.Draw(ds, value, L.CcoTable, L.CcoTableValueRight, baseline, c, TextAlign.Right);
    }

    private void DrawNbp(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a, bool use24h)
    {
        var c = P.Nbp;
        var n = s.Nbp;
        Header(ds, t, L.NbpBlock, Strings.S("num_nbp", "NBP"), Strings.S("unit_mmhg", "mmHg"), c);
        var dim = P.Dim(c, 0.7f);
        var mode = n.Mode switch
        {
            NbpMode.Manual => Strings.S("nbp_mode_manual", "Manual"),
            NbpMode.Stat => Strings.S("nbp_mode_stat", "Stat"),
            _ => Strings.S("nbp_mode_auto", "Auto"),
        };
        t.Draw(ds, mode, L.ColumnHeading, L.NbpHeadModeX, L.NbpHeadBaseline, dim);
        if (n.Mode == NbpMode.Auto)
            t.Draw(ds, IntervalText(n.IntervalMinutes), L.ColumnHeading, L.NbpHeadIntervalX, L.NbpHeadBaseline, dim);
        if (n.LastMeasured is { } last)
            t.Draw(ds, V.Clock(last, use24h), L.ColumnHeading, L.NbpHeadTimeRight, L.NbpHeadBaseline, dim, TextAlign.Right);
        Limits(ds, t, s.Limits.NbpSys, L.NbpLimitBaseline, c, false);

        if (n.Measuring)
        {
            Value(ds, t, a, AlarmParam.Nbp, V.Int(n.CuffPressure), L.NbpValue, L.NbpValueX, L.NbpValueBaseline, c, L.NbpSideRight - 34f - L.NbpValueX);
            t.Draw(ds, Strings.S("nbp_measuring", "Measuring"), L.MeasuringText, L.NbpMeanX, L.NbpMeanBaseline - 6f, c);
        }
        else
        {
            Value(ds, t, a, AlarmParam.Nbp, V.Pair(n.Systolic, n.Diastolic), L.NbpValue, L.NbpValueX, L.NbpValueBaseline, c, L.NbpSideRight - 34f - L.NbpValueX);
            t.Draw(ds, V.Paren(n.MeanOrComputed), L.NbpMean, L.NbpMeanX, L.NbpMeanBaseline, c, TextAlign.InkLeft);
        }
        SideLimits(ds, t, s.Limits.NbpDia, s.Limits.NbpMean, L.NbpSideBaselines, L.NbpSideRight, c);
    }

    // ------------------------------------------------------------------------------- helpers

    /// <summary>A pressure's label from the state; the default token is localized.</summary>
    internal static string PressureLabel(PressureState p, string key, string defaultLabel) =>
        p.Label == defaultLabel ? Strings.S(key, defaultLabel) : p.Label;

    private static void Header(CanvasDrawingSession ds, TextCache t, Box block, string label, string unit, Color c)
    {
        t.Draw(ds, label, L.BlockLabel, L.NumLabelX, block.Y0 + L.LabelBaselineFromTop, c);
        t.Draw(ds, unit, L.BlockUnit, L.NumLabelX, block.Y0 + L.UnitBaselineFromTop, P.Dim(c));
    }

    /// <summary>Alarm limits, high above low, right-aligned at the limit column.</summary>
    private static void Limits(CanvasDrawingSession ds, TextCache t, AlarmLimit limit, float lowBaseline, Color c, bool decimals)
    {
        if (!limit.Enabled) return;
        var dim = P.Dim(c);
        t.Draw(ds, decimals ? V.Fixed1(limit.High) : V.Int(limit.High), L.Limit, L.LimitRight, lowBaseline - L.LimitLineGap, dim, TextAlign.Right);
        t.Draw(ds, decimals ? V.Fixed1(limit.Low) : V.Int(limit.Low), L.Limit, L.LimitRight, lowBaseline, dim, TextAlign.Right);
    }

    private static void SideLimits(CanvasDrawingSession ds, TextCache t, AlarmLimit first, AlarmLimit second, float[] baselines, float right, Color c)
    {
        var dim = P.Dim(c, 0.55f);
        if (first.Enabled)
        {
            t.Draw(ds, V.Int(first.High), L.SideLimit, right, baselines[0], dim, TextAlign.Right);
            t.Draw(ds, V.Int(first.Low), L.SideLimit, right, baselines[1], dim, TextAlign.Right);
        }
        if (second.Enabled)
        {
            t.Draw(ds, V.Int(second.High), L.SideLimit, right, baselines[2], dim, TextAlign.Right);
            t.Draw(ds, V.Int(second.Low), L.SideLimit, right, baselines[3], dim, TextAlign.Right);
        }
    }

    /// <summary>
    /// Main numeric, ink-left anchored; while its alarm flashes it is drawn inverse on the alarm
    /// colour. Returns the right edge of the ink.
    /// </summary>
    internal static float Value(CanvasDrawingSession ds, TextCache t, AlarmVisuals a, AlarmParam param, string value,
        TextStyle style, float x, float baseline, Color color, float maxWidth)
    {
        if (ReferenceEquals(value, V.Unknown)) style = style.Reduced;
        var m = t.Measure(value, style);
        var inkWidth = m.InkRight - m.InkLeft;
        var fit = inkWidth > maxWidth ? maxWidth / inkWidth : 1f;
        inkWidth *= fit;
        if (a.Highlight(param, out var box, out var fg))
        {
            var pad = L.AlarmHighlightPad;
            var top = baseline - style.Size * MonitorFonts.CapHeight - pad;
            ds.FillRectangle(x - pad, top, inkWidth + pad * 2f, baseline + pad - top, box);
            color = fg;
        }
        t.Draw(ds, value, style, x, baseline, color, TextAlign.InkLeft, fit < 1f ? m.Advance * fit : 0f);
        return x + inkWidth;
    }

    private string IntervalText(int minutes)
    {
        var key = (Strings.Current, minutes);
        if (_intervalText.TryGetValue(key, out var s)) return s;
        s = string.Format(CultureInfo.InvariantCulture, Strings.S("nbp_interval_min", "{0} min"), minutes);
        _intervalText[key] = s;
        return s;
    }
}
