using System.Numerics;
using Microsoft.Graphics.Canvas;
using Windows.UI;

namespace PatientVision.App.Rendering;

/// <summary>
/// Bitmap cache of one rarely-changing part of the screen (a design-space box), kept at device
/// resolution. The owner passes a signature of everything the part depends on; while it is
/// unchanged (and the device, scale and DPI are the same) the cached bitmap is drawn 1:1 instead of
/// re-issuing the part's text, icons and gradients.
/// </summary>
public sealed class LayerCache : IDisposable
{
    private static readonly Color Transparent = Color.FromArgb(0, 0, 0, 0);

    private readonly Box _area;
    private CanvasRenderTarget? _target;
    private CanvasDevice? _device;
    private float _scale;
    private float _dpi;
    private long _signature;
    private bool _valid;

    public LayerCache(Box area) => _area = area;

    /// <summary>Force a redraw on the next frame.</summary>
    public void Invalidate() => _valid = false;

    /// <summary>
    /// A drawing session (design coordinates) into the cleared layer when it must be redrawn, or null
    /// when the cached bitmap is still valid for <paramref name="signature"/>. Dispose the session
    /// before calling <see cref="Present"/>.
    /// </summary>
    public CanvasDrawingSession? BeginRedraw(CanvasDrawingSession ds, long signature)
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
            _valid = false;
        }
        if (_valid && signature == _signature) return null;

        _valid = true;
        _signature = signature;
        var ls = _target.CreateDrawingSession();
        ls.Clear(Transparent);
        ls.TextAntialiasing = ds.TextAntialiasing;
        ls.Transform = Matrix3x2.CreateTranslation(-_area.X0, -_area.Y0) * Matrix3x2.CreateScale(scale);
        return ls;
    }

    /// <summary>Draw the cached bitmap 1:1 in device pixels at the layer's place.</summary>
    public void Present(CanvasDrawingSession ds)
    {
        if (_target == null) return;
        var t = ds.Transform;
        var px = _dpi / 96f;
        var ox = MathF.Round((t.M31 + _area.X0 * _scale) * px) / px;
        var oy = MathF.Round((t.M32 + _area.Y0 * _scale) * px) / px;
        ds.Transform = Matrix3x2.CreateTranslation(ox, oy);
        ds.DrawImage(_target);
        ds.Transform = t;
    }

    public void Dispose() => _target?.Dispose();
}
