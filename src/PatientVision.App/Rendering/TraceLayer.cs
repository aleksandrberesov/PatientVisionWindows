using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Windows.UI;

namespace PatientVision.App.Rendering;

/// <summary>How a row is currently painted in the <see cref="TraceLayer"/>.</summary>
public enum TraceMode { Trace, Flat }

/// <summary>What of a row is already in the <see cref="TraceLayer"/> bitmap, and what the next paint wants.</summary>
public sealed class RowPaintState
{
    /// <summary>Repaint the whole row on the next frame.</summary>
    public bool Full { get; set; } = true;

    /// <summary>Head column at the last paint (-1 = never painted).</summary>
    public int Head { get; set; } = -1;

    /// <summary>Columns the write head advanced since the last paint.</summary>
    public double PendingColumns { get; set; }

    public TraceMode Mode { get; set; }

    public float Gain { get; set; } = float.NaN;

    /// <summary>Mode requested for the next paint.</summary>
    public TraceMode WantMode { get; set; }

    /// <summary>Gain requested for the next paint (ECG rows).</summary>
    public float WantGain { get; set; } = 1f;
}

/// <summary>
/// Offscreen bitmap (device resolution) holding every sweep trace. Each frame only the columns the
/// write head crossed since the last paint, plus the erase gap ahead of it, are cleared and stroked
/// again as one small path per row, so the per-frame cost is nine short geometries and one
/// DrawImage regardless of trace length. A row is repainted completely after a reset, a lead / gain /
/// mode change, a backlog longer than one sweep, or a resize.
/// </summary>
public sealed class TraceLayer : IDisposable
{
    private static readonly Color Transparent = Color.FromArgb(0, 0, 0, 0);

    private readonly Box _area = new(0f, MonitorLayout.RowEdges[0], MonitorLayout.WaveAreaRight, MonitorLayout.RowEdges[^1]);
    private CanvasRenderTarget? _target;
    private CanvasDevice? _device;
    private float _scale;
    private float _dpi;

    public void Draw(CanvasDrawingSession ds, IReadOnlyList<WaveRow> rows, CanvasStrokeStyle traceStyle, CanvasStrokeStyle dashStyle)
    {
        var t = ds.Transform;
        var scale = MathF.Sqrt(MathF.Abs(t.M11 * t.M22));
        var device = ds.Device;
        if (_target == null || !ReferenceEquals(device, _device) || MathF.Abs(scale - _scale) > 0.0005f || ds.Dpi != _dpi)
        {
            _target?.Dispose();
            _device = device;
            _scale = scale;
            _dpi = ds.Dpi;
            _target = new CanvasRenderTarget(ds, _area.Width * scale, _area.Height * scale);
            for (var i = 0; i < rows.Count; i++) rows[i].Paint.Full = true;
        }

        using (var ls = _target.CreateDrawingSession())
        {
            ls.Transform = Matrix3x2.CreateTranslation(-_area.X0, -_area.Y0) * Matrix3x2.CreateScale(scale);
            for (var i = 0; i < rows.Count; i++) PaintRow(ls, rows[i], traceStyle, dashStyle);
        }

        // Draw 1:1 in device pixels (snap the origin so the bitmap is not resampled).
        var px = _dpi / 96f;
        var ox = MathF.Round((t.M31 + _area.X0 * scale) * px) / px;
        var oy = MathF.Round((t.M32 + _area.Y0 * scale) * px) / px;
        ds.Transform = Matrix3x2.CreateTranslation(ox, oy);
        ds.DrawImage(_target);
        ds.Transform = t;
    }

    private static void PaintRow(CanvasDrawingSession ls, WaveRow row, CanvasStrokeStyle traceStyle, CanvasStrokeStyle dashStyle)
    {
        var p = row.Paint;
        var trace = row.Trace;
        var cols = trace.Columns;
        var head = trace.HeadColumn;
        var mode = p.WantMode;
        var gain = p.WantGain;
        var width = row.IsEcg ? MonitorLayout.EcgTraceWidth : MonitorLayout.TraceWidth;
        var full = p.Full || p.Mode != mode || p.Gain != gain || p.Head < 0;

        if (full)
        {
            Clear(ls, row, 0, cols);
            if (mode == TraceMode.Flat)
            {
                var y = row.ValueToY(0f);
                ls.DrawLine(MonitorLayout.TraceX0, y, MonitorLayout.TraceX1, y, row.Color, MonitorLayout.FlatLineWidth, dashStyle);
            }
            else
            {
                Stroke(ls, row, 0, cols - 1, gain, width, traceStyle);
            }
            p.Full = false;
            p.Mode = mode;
            p.Gain = gain;
            p.Head = head;
            p.PendingColumns = 0;
            return;
        }
        if (mode == TraceMode.Flat || head == p.Head) return;

        // Columns from the last painted head to the current head, then the erase gap ahead.
        var from = p.Head;
        var span = (head - from + cols) % cols;
        var clear = Math.Min(span + trace.EraseGapColumns + 1, cols);
        if (from + clear <= cols)
        {
            Clear(ls, row, from, clear);
        }
        else
        {
            Clear(ls, row, from, cols - from);
            Clear(ls, row, 0, clear - (cols - from));
        }

        if (from + span < cols)
        {
            Stroke(ls, row, Math.Max(0, from - 1), from + span, gain, width, traceStyle);
        }
        else
        {
            Stroke(ls, row, Math.Max(0, from - 1), cols - 1, gain, width, traceStyle);
            Stroke(ls, row, 0, head, gain, width, traceStyle);
        }
        p.Head = head;
        p.PendingColumns = 0;
    }

    private static void Clear(CanvasDrawingSession ls, WaveRow row, int fromColumn, int count)
    {
        if (count <= 0) return;
        var x0 = MonitorLayout.TraceX0 + fromColumn;
        var blend = ls.Blend;
        ls.Blend = CanvasBlend.Copy;
        // The first and last columns also own the stroke overhang beyond the trace area.
        var left = fromColumn == 0 ? 0f : x0;
        var right = fromColumn + count >= row.Trace.Columns ? MonitorLayout.WaveAreaRight : x0 + count;
        ls.FillRectangle(left, row.Box.Y0, right - left, row.Box.Height, Transparent);
        ls.Blend = blend;
    }

    /// <summary>Stroke columns [first, last] as one path (one figure per run of valid columns).</summary>
    private static void Stroke(CanvasDrawingSession ls, WaveRow row, int first, int last, float gain, float width,
        CanvasStrokeStyle style)
    {
        if (last < first) return;
        var trace = row.Trace;
        var x0 = MonitorLayout.TraceX0 + 0.5f;
        using var pb = new CanvasPathBuilder(ls);
        var open = false;
        var any = false;
        for (var c = first; c <= last; c++)
        {
            if (!trace.IsValid(c))
            {
                if (open)
                {
                    pb.EndFigure(CanvasFigureLoop.Open);
                    open = false;
                }
                continue;
            }

            var col = trace.GetColumn(c);
            var x = x0 + c;
            var yFirst = row.ValueToY(col.First * gain);
            if (!open)
            {
                pb.BeginFigure(x, yFirst);
                open = true;
                any = true;
            }
            else
            {
                pb.AddLine(x, yFirst);
            }

            // Keep the extremes of the column (sharp R / S peaks survive decimation).
            var yMin = row.ValueToY(col.Min * gain);
            var yMax = row.ValueToY(col.Max * gain);
            if (MathF.Abs(yMin - yMax) > 1f)
            {
                pb.AddLine(x, col.MinFirst ? yMin : yMax);
                pb.AddLine(x, col.MinFirst ? yMax : yMin);
            }
            pb.AddLine(x, row.ValueToY(col.Last * gain));
        }
        if (open) pb.EndFigure(CanvasFigureLoop.Open);
        if (!any) return;
        using var geometry = CanvasGeometry.CreatePath(pb);
        ls.DrawGeometry(geometry, row.Color, width, style);
    }

    public void Dispose() => _target?.Dispose();
}
