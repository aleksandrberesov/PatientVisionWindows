using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Windows.UI;

namespace PatientVision.App.Rendering;

/// <summary>Horizontal anchor of a text run: by advance box, or by ink (glyph outline) box.</summary>
public enum TextAlign { Left, Right, Center, InkLeft, InkRight, InkCenter }

/// <summary>Scaled metrics of a cached text run, relative to its anchor origin and baseline.</summary>
public readonly record struct TextMetrics(float Advance, float InkLeft, float InkRight, float InkTop, float InkBottom);

/// <summary>
/// Caches a small LRU of <see cref="CanvasTextLayout"/>s keyed by (text, style), so steady-state frames allocate
/// nothing. Formats come from <see cref="MonitorTextFormats"/>, which realizes them off the UI thread; until a style's
/// format is ready its text is drawn in a system font and not cached. Text is positioned by baseline; the style's
/// condense factor is applied as a scale transform around the anchor.
/// </summary>
public sealed class TextCache : IDisposable
{
    private const int Capacity = 768;

    private sealed class Entry
    {
        public required CanvasTextLayout Layout;
        public float Advance;
        public float Baseline;
        public float InkLeft;
        public float InkRight;
        public float InkTop;
        public float InkBottom;
        public long Stamp;
    }

    private readonly Dictionary<(string Text, TextStyle Style), Entry> _layouts = new();
    private readonly Dictionary<TextStyle, CanvasTextFormat> _systemFormats = new();
    private readonly List<Entry> _transient = new();   // drawn with a system font this frame, disposed next frame
    private CanvasDevice? _device;
    private long _stamp;

    public TextCache() => MonitorTextFormats.Warm();

    /// <summary>
    /// Runs measured or drawn so far in the fallback system font, because their style's format was not ready yet. A
    /// bitmap cache that draws text compares it before and after a redraw: if it grew, the bitmap holds fallback text
    /// and must be redrawn on a later frame.
    /// </summary>
    public long FallbackRuns { get; private set; }

    /// <summary>Call once per frame before drawing text.</summary>
    public void BeginFrame(CanvasDrawingSession ds)
    {
        DisposeTransient();
        var device = ds.Device;
        if (!ReferenceEquals(device, _device))
        {
            Clear();
            _device = device;
        }
        _stamp++;
        ds.TextAntialiasing = CanvasTextAntialiasing.Grayscale;
    }

    public TextMetrics Measure(string text, TextStyle style)
    {
        var e = Get(text, style);
        var sx = style.ScaleX;
        return new TextMetrics(e.Advance * sx, e.InkLeft * sx, e.InkRight * sx, e.InkTop - e.Baseline, e.InkBottom - e.Baseline);
    }

    /// <summary>
    /// Draw <paramref name="text"/> with its baseline at <paramref name="baseline"/>, anchored at
    /// <paramref name="x"/> per <paramref name="align"/>. When <paramref name="maxWidth"/> &gt; 0 the
    /// run is condensed further to fit. Returns the drawn advance width.
    /// </summary>
    public float Draw(CanvasDrawingSession ds, string text, TextStyle style, float x, float baseline, Color color,
        TextAlign align = TextAlign.Left, float maxWidth = 0f)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        var e = Get(text, style);
        var sx = style.ScaleX;
        if (maxWidth > 0f && e.Advance * sx > maxWidth) sx = maxWidth / e.Advance;

        var ox = align switch
        {
            TextAlign.Right => x - e.Advance * sx,
            TextAlign.Center => x - e.Advance * sx * 0.5f,
            TextAlign.InkLeft => x - e.InkLeft * sx,
            TextAlign.InkRight => x - e.InkRight * sx,
            TextAlign.InkCenter => x - (e.InkLeft + e.InkRight) * 0.5f * sx,
            _ => x,
        };
        var saved = ds.Transform;
        ds.Transform = Matrix3x2.CreateScale(sx, 1f) * Matrix3x2.CreateTranslation(ox, baseline - e.Baseline) * saved;
        ds.DrawTextLayout(e.Layout, 0f, 0f, color);
        ds.Transform = saved;
        return e.Advance * sx;
    }

    private Entry Get(string text, TextStyle style)
    {
        if (_layouts.TryGetValue((text, style), out var hit))
        {
            hit.Stamp = _stamp;
            return hit;
        }

        var ready = MonitorTextFormats.TryGet(style, out var format);
        if (!ready) format = SystemFormat(style);
        if (ready && _layouts.Count >= Capacity) EvictOldest();

        var layout = new CanvasTextLayout(_device ?? CanvasDevice.GetSharedDevice(), text, format, 4096f, 0f);
        if (style.Tracking != 0f && text.Length > 1)
            layout.SetCharacterSpacing(0, text.Length - 1, 0f, style.Tracking * style.Size, 0f);
        var ink = layout.DrawBounds;
        var entry = new Entry
        {
            Layout = layout,
            Advance = (float)layout.LayoutBounds.Width,
            Baseline = layout.LineMetrics.Length > 0 ? layout.LineMetrics[0].Baseline : style.Size * 0.93f,
            InkLeft = (float)ink.X,
            InkRight = (float)(ink.X + ink.Width),
            InkTop = (float)ink.Y,
            InkBottom = (float)(ink.Y + ink.Height),
            Stamp = _stamp,
        };
        if (ready)
        {
            _layouts[(text, style)] = entry;
        }
        else
        {
            _transient.Add(entry);
            FallbackRuns++;
        }
        return entry;
    }

    private CanvasTextFormat SystemFormat(TextStyle style)
    {
        if (_systemFormats.TryGetValue(style, out var f)) return f;
        f = MonitorTextFormats.CreateSystemFormat(style);
        _systemFormats[style] = f;
        return f;
    }

    private void DisposeTransient()
    {
        foreach (var e in _transient) e.Layout.Dispose();
        _transient.Clear();
    }

    private void EvictOldest()
    {
        // Rare (only when more than Capacity distinct strings were drawn): drop the older half.
        var stamps = new long[_layouts.Count];
        var i = 0;
        foreach (var e in _layouts.Values) stamps[i++] = e.Stamp;
        Array.Sort(stamps);
        var cutoff = stamps[stamps.Length / 2];
        var stale = new List<(string, TextStyle)>();
        foreach (var kv in _layouts)
            if (kv.Value.Stamp <= cutoff) stale.Add(kv.Key);
        foreach (var key in stale)
        {
            _layouts[key].Layout.Dispose();
            _layouts.Remove(key);
        }
    }

    private void Clear()
    {
        DisposeTransient();
        foreach (var e in _layouts.Values) e.Layout.Dispose();
        _layouts.Clear();
        // The realized Roboto formats belong to MonitorTextFormats and outlive this cache: realizing one again
        // would repeat its file lookup.
        foreach (var f in _systemFormats.Values) f.Dispose();
        _systemFormats.Clear();
    }

    public void Dispose() => Clear();
}
