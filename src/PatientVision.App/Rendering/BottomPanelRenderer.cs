using Microsoft.Graphics.Canvas;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;
using L = PatientVision.App.Rendering.MonitorLayout;
using P = PatientVision.App.Rendering.MonitorPalette;
using V = PatientVision.App.Rendering.ValueText;

namespace PatientVision.App.Rendering;

/// <summary>
/// Bottom-left section (section E rows A and B): the other-bed overview cluster on its navy panel,
/// the Temp block and the SvO2 block.
/// </summary>
public sealed class BottomPanelRenderer
{
    public void Draw(CanvasDrawingSession ds, MonitorState s, TextCache t, IconPainter icons, AlarmVisuals a)
    {
        ds.FillRectangle(L.NavyPanel.ToRect(), P.NavyPanel);
        ds.FillRectangle(L.NavyStrip.ToRect(), P.NavyStrip);
        ds.DrawLine(0f, L.RowEdges[^1], L.NavyPanel.X1, L.RowEdges[^1], P.SeparatorShadow, 1.5f);
        ds.DrawLine(0f, L.BottomSepY, L.W, L.BottomSepY, P.Separator, L.SeparatorWidth);
        DrawOtherBed(ds, s.OtherBed, t, icons);
        DrawTemp(ds, s, t, a);
        DrawSvo2(ds, s, t, a);
    }

    private static void DrawOtherBed(CanvasDrawingSession ds, OtherBedState ob, TextCache t, IconPainter icons)
    {
        t.Draw(ds, ob.Label, L.ObLabel, L.ObLabelX, L.ObLabelBaseline, P.OtherBedLabel, TextAlign.Left, L.ObBar.X0 - L.ObLabelX - 4f);
        var bar = L.ObBar;
        ds.FillRoundedRectangle(bar.ToRect(), 3f, 3f, P.OtherBedBar);
        t.Draw(ds, ob.BedText, L.ObBarText, L.ObBarTextX, L.ObBarTextBaseline, P.OtherBedBarText, TextAlign.Left, bar.X1 - L.ObBarTextX - 6f);

        var tile = L.ObGearTile;
        ds.FillRoundedRectangle(tile.ToRect(), 6f, 6f, P.GearTile);
        icons.Gear(ds, tile, P.GearGlyph, P.GearTile);

        t.Draw(ds, Strings.S("num_hr", "HR"), L.ObParamLabel, L.ObParamLabelX, L.ObHrLabelBaseline, P.Dim(P.Ecg, 0.85f));
        t.Draw(ds, V.Int(ob.HeartRate), L.ObHrValue, L.ObValueX, L.ObHrBaseline, P.Ecg, TextAlign.InkLeft);
        t.Draw(ds, Strings.S("num_spo2", "SpO2"), L.ObParamLabel, L.ObParamLabelX, L.ObSpo2LabelBaseline, P.Dim(P.Spo2, 0.85f));
        t.Draw(ds, V.Int(ob.Spo2), L.ObSpo2Value, L.ObValueX, L.ObSpo2Baseline, P.Spo2, TextAlign.InkLeft);

        t.Draw(ds, Strings.S("num_nbp", "NBP"), L.ObParamLabel, L.ObNbpLabelX, L.ObNbpLabelBaseline, P.Dim(P.Nbp, 0.8f));
        t.Draw(ds, V.Pair(ob.NbpSystolic, ob.NbpDiastolic), L.ObNbpValue, L.ObNbpValueX, L.ObNbpValueBaseline, P.Nbp, TextAlign.InkLeft);
        t.Draw(ds, V.Paren(ob.NbpMean), L.ObNbpMean, L.ObNbpMeanX, L.ObNbpMeanBaseline, P.Dim(P.Nbp, 0.85f), TextAlign.InkLeft);
    }

    private static void DrawTemp(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a)
    {
        var c = P.Temp;
        var temp = s.Temperature;
        var dim = P.Dim(c, 0.6f);
        t.Draw(ds, Strings.S("num_temp", "Temp"), L.BlockLabel, L.TempLabelX, L.TempLabelBaseline, c);
        t.Draw(ds, Strings.S("unit_celsius", "°C"), L.BlockUnit, L.TempLabelX, L.TempUnitBaseline, dim);

        TempRow(ds, t, a, temp.T1Label, temp.T1, s.Limits.T1, L.T1Baseline, c, dim);
        TempRow(ds, t, a, temp.T2Label, temp.T2, s.Limits.T2, L.T2Baseline, c, dim);

        t.Draw(ds, Strings.S("temp_delta", "ΔT"), L.TempTag, L.DeltaLabelX, L.DeltaBaseline - 2f, dim);
        t.Draw(ds, V.Fixed1(temp.DeltaT), L.DeltaValue, L.DeltaValueX, L.DeltaBaseline, c, TextAlign.InkLeft);
    }

    private static void TempRow(CanvasDrawingSession ds, TextCache t, AlarmVisuals a, string tag, double value,
        AlarmLimit limit, float baseline, Windows.UI.Color c, Windows.UI.Color dim)
    {
        if (limit.Enabled)
        {
            t.Draw(ds, V.Fixed1(limit.High), L.TempLimit, L.TempLimitRight, baseline - 21f, dim, TextAlign.Right);
            t.Draw(ds, V.Fixed1(limit.Low), L.TempLimit, L.TempLimitRight, baseline - 2f, dim, TextAlign.Right);
        }
        t.Draw(ds, tag, L.TempTag, L.TempTagX, baseline - 2f, dim);
        NumericsRenderer.Value(ds, t, a, AlarmParam.Temp, V.Fixed1(value), L.TempValue, L.TempValueX, baseline, c, L.DeltaLabelX - 10f - L.TempValueX);
    }

    private static void DrawSvo2(CanvasDrawingSession ds, MonitorState s, TextCache t, AlarmVisuals a)
    {
        var c = P.Svo2;
        var dim = P.Dim(c, 0.6f);
        t.Draw(ds, Strings.S("num_svo2", "SvO2"), L.BlockLabel, L.Svo2LabelX, L.Svo2LabelBaseline, c);
        var lim = s.Limits.Svo2;
        if (lim.Enabled)
        {
            t.Draw(ds, V.Int(lim.High), L.TempLimit, L.Svo2LimitRight, L.Svo2LimitBaseline - 21f, dim, TextAlign.Right);
            t.Draw(ds, V.Int(lim.Low), L.TempLimit, L.Svo2LimitRight, L.Svo2LimitBaseline, dim, TextAlign.Right);
        }
        NumericsRenderer.Value(ds, t, a, AlarmParam.Svo2, V.Int(s.Svo2), L.Svo2Value, L.Svo2ValueX, L.Svo2ValueBaseline, c, L.Svo2PercentX - 8f - L.Svo2ValueX);
        t.Draw(ds, Strings.S("unit_percent", "%"), L.Svo2Percent, L.Svo2PercentX, L.Svo2PercentBaseline, dim);

        // Signal-quality indicator: five stacked segments, all lit.
        var b = L.Svo2Bars;
        var n = L.Svo2BarSegments;
        var pitch = b.Height / n;
        var segH = pitch * 0.70f;
        for (var i = 0; i < n; i++)
        {
            var y = b.Y0 + i * pitch + (pitch - segH) * 0.5f;
            ds.FillRectangle(b.X0, y, b.Width, segH, c);
        }
    }
}
