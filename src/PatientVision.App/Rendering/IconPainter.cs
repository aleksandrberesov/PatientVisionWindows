using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Windows.UI;

namespace PatientVision.App.Rendering;

/// <summary>
/// Vector icons of the header, the other-bed cluster and the SmartKeys. Each icon is drawn in a
/// local 32 x 32 box centred on the origin and placed with a translate/scale transform; complex
/// outlines are built once per device as <see cref="CanvasGeometry"/>.
/// </summary>
public sealed class IconPainter : IDisposable
{
    private CanvasDevice? _device;
    private CanvasGeometry? _bell;
    private CanvasGeometry? _gear;
    private CanvasGeometry? _person;
    private CanvasGeometry? _hand;
    private CanvasGeometry? _speaker;
    private CanvasGeometry? _eye;
    private CanvasGeometry? _bowTie;
    private CanvasGeometry? _relearn;
    private CanvasGeometry? _power;
    private CanvasGeometry? _wifi;
    private readonly CanvasStrokeStyle _round = new()
    {
        StartCap = CanvasCapStyle.Round,
        EndCap = CanvasCapStyle.Round,
        LineJoin = CanvasLineJoin.Round,
    };

    public void BeginFrame(CanvasDrawingSession ds)
    {
        var device = ds.Device;
        if (ReferenceEquals(device, _device)) return;
        DisposeGeometry();
        _device = device;
        _bell = BuildBell(device);
        _gear = BuildGear(device);
        _person = BuildPerson(device);
        _hand = BuildHand(device);
        _speaker = BuildSpeaker(device);
        _eye = BuildEye(device);
        _bowTie = BuildBowTie(device);
        _relearn = BuildArc(device, 0f, 0f, 10f, -60f, 290f);
        _power = BuildArc(device, 0f, 1f, 7.5f, -50f, 280f);
        _wifi = BuildWifi(device);
    }

    // ------------------------------------------------------------------------------- header

    public void Person(CanvasDrawingSession ds, Box box, Color color)
    {
        using var _ = Place(ds, box.CenterX, box.CenterY, box.Height / 32f);
        ds.FillGeometry(_person!, color);
    }

    public void Wifi(CanvasDrawingSession ds, Box box, Color color)
    {
        using var _ = Place(ds, box.CenterX, box.CenterY, box.Height / 26f);
        ds.DrawGeometry(_wifi!, color, 2.6f, _round);
        ds.FillCircle(0f, 10f, 2.4f, color);
    }

    public void Battery(CanvasDrawingSession ds, Box box, int percent)
    {
        var capW = 3.5f;
        var body = new Box(box.X0 + capW, box.Y0, box.X1, box.Y1);
        ds.FillRectangle(box.X0, box.CenterY - 4.5f, capW, 9f, MonitorPalette.BatteryOutline);
        ds.FillRoundedRectangle(body.ToRect(), 2f, 2f, MonitorPalette.BatteryEmpty);
        var inner = body.Inset(2.5f);
        var frac = Math.Clamp(percent, 0, 100) / 100f;
        var fillW = inner.Width * frac;
        var fill = percent <= 20 ? MonitorPalette.BatteryLow : MonitorPalette.BatteryFill;
        if (fillW > 0.5f) ds.FillRectangle(inner.X1 - fillW, inner.Y0, fillW, inner.Height, fill);
        ds.DrawRoundedRectangle(body.ToRect(), 2f, 2f, MonitorPalette.BatteryOutline, 1.3f);
    }

    /// <summary>Alarm bell; crossed when audio is paused or off.</summary>
    public void Bell(CanvasDrawingSession ds, float cx, float cy, float size, Color color, bool crossed, bool filled = false)
    {
        using var _ = Place(ds, cx, cy, size / 32f);
        if (filled) ds.FillGeometry(_bell!, color);
        else ds.DrawGeometry(_bell!, color, 2.2f, _round);
        ds.FillCircle(0f, 11.5f, 2.6f, color);
        if (crossed)
        {
            ds.DrawLine(-13f, -13f, 13f, 13f, MonitorPalette.HeaderBackground, 5f, _round);
            ds.DrawLine(-13f, -13f, 13f, 13f, color, 2.4f, _round);
        }
    }

    public void Gear(CanvasDrawingSession ds, Box box, Color color, Color hole)
    {
        using var _ = Place(ds, box.CenterX, box.CenterY, box.Width / 64f * 1.1f);
        ds.FillGeometry(_gear!, color);
        ds.FillCircle(0f, 0f, 6f, hole);
    }

    // ------------------------------------------------------------------------------- SmartKeys

    public void SmartKeyIcon(CanvasDrawingSession ds, SmartKey key, float cx, float cy, float size, Color color)
    {
        using var _ = Place(ds, cx, cy, size / 32f);
        switch (key)
        {
            case SmartKey.Standby:
                ds.DrawCircle(0f, 0f, 15f, color, 2.4f);
                ds.DrawGeometry(_power!, color, 2.2f, _round);
                ds.DrawLine(0f, -8f, 0f, -1f, color, 2.2f, _round);
                break;
            case SmartKey.NbpStartStop:
                ds.FillGeometry(_hand!, color);
                ds.DrawLine(9f, -13f, 12f, -16f, color, 1.8f, _round);
                ds.DrawLine(11f, -8f, 15f, -9f, color, 1.8f, _round);
                ds.DrawLine(5f, -15f, 5.5f, -19f, color, 1.8f, _round);
                break;
            case SmartKey.DrugCalc:
                {
                    var saved = ds.Transform;
                    ds.Transform = Matrix3x2.CreateRotation(-MathF.PI / 4f) * saved;
                    ds.FillRoundedRectangle(-8f, -4.5f, 14f, 9f, 1.5f, 1.5f, color);
                    ds.DrawLine(-14f, 0f, -8f, 0f, color, 2.2f, _round);
                    ds.DrawLine(-14f, -5f, -14f, 5f, color, 2.4f, _round);
                    ds.DrawLine(6f, 0f, 15f, 0f, color, 1.6f, _round);
                    ds.Transform = saved;
                    break;
                }
            case SmartKey.ZeroIbp:
                ds.DrawLine(-12f, -8f, -5f, 0f, color, 2.6f, _round);
                ds.DrawLine(-5f, 0f, -12f, 8f, color, 2.6f, _round);
                ds.DrawLine(-3f, -8f, 4f, 0f, color, 2.6f, _round);
                ds.DrawLine(4f, 0f, -3f, 8f, color, 2.6f, _round);
                ds.FillCircle(10f, 0f, 2.4f, color);
                ds.FillCircle(-14f, -12f, 1.6f, color);
                break;
            case SmartKey.MarkEvent:
                ds.DrawGeometry(_bowTie!, color, 2.2f, _round);
                ds.DrawLine(0f, -14f, 0f, 14f, color, 2f, _round);
                break;
            case SmartKey.ScreenSetup:
                ds.DrawRoundedRectangle(-14f, -12f, 28f, 19f, 1.5f, 1.5f, color, 2.2f);
                ds.FillRectangle(-11f, -9f, 22f, 13f, MonitorPalette.Dim(color, 0.55f));
                ds.DrawLine(0f, 7f, 0f, 11f, color, 2.2f);
                ds.DrawLine(-7f, 12f, 7f, 12f, color, 2.4f, _round);
                break;
            case SmartKey.Review:
                ds.DrawRoundedRectangle(-14f, -11f, 28f, 22f, 2f, 2f, color, 2.2f);
                ds.DrawLine(-14f, -5f, 14f, -5f, color, 2f);
                ds.DrawLine(-9f, 5f, -4f, 0f, color, 1.8f, _round);
                ds.DrawLine(-4f, 0f, 1f, 4f, color, 1.8f, _round);
                ds.DrawLine(1f, 4f, 9f, -1f, color, 1.8f, _round);
                break;
            case SmartKey.AlarmsReset:
                ds.FillRoundedRectangle(-16f, -16f, 32f, 32f, 4f, 4f, MonitorPalette.AlarmsResetTile);
                {
                    var saved = ds.Transform;
                    ds.Transform = Matrix3x2.CreateScale(0.62f) * saved;
                    ds.DrawGeometry(_bell!, MonitorPalette.AlarmsResetGlyph, 3.2f, _round);
                    ds.FillCircle(0f, 11.5f, 3f, MonitorPalette.AlarmsResetGlyph);
                    ds.Transform = saved;
                }
                ds.DrawLine(-11f, -11f, 11f, 11f, MonitorPalette.AlarmsResetGlyph, 2.4f, _round);
                break;
            case SmartKey.AudioPause:
                ds.DrawGeometry(_bell!, color, 2.4f, _round);
                ds.FillCircle(0f, 11.5f, 2.6f, color);
                ds.DrawLine(-3f, -2f, -3f, 5f, color, 2.2f, _round);
                ds.DrawLine(3f, -2f, 3f, 5f, color, 2.2f, _round);
                break;
            case SmartKey.PrivacyMode:
                ds.FillGeometry(_eye!, color);
                ds.FillCircle(0f, 0f, 5.2f, MonitorPalette.SmartKeyBottom);
                ds.FillCircle(0f, 0f, 2.6f, color);
                break;
            case SmartKey.VolumeSetup:
                ds.FillGeometry(_speaker!, color);
                ds.DrawLine(7f, -6f, 9f, 0f, color, 2f, _round);
                ds.DrawLine(9f, 0f, 7f, 6f, color, 2f, _round);
                ds.DrawLine(11f, -11f, 14.5f, 0f, color, 2f, _round);
                ds.DrawLine(14.5f, 0f, 11f, 11f, color, 2f, _round);
                break;
            case SmartKey.AlarmSetup:
                ds.DrawGeometry(_bell!, color, 2.2f, _round);
                ds.FillCircle(0f, 11.5f, 2.4f, color);
                ds.DrawLine(9f, -15f, 15f, -9f, color, 2.2f, _round);
                break;
            case SmartKey.ReLearn:
                ds.DrawGeometry(_relearn!, color, 2.6f, _round);
                ds.DrawLine(5f, -8.7f, 4f, -15.5f, color, 2.6f, _round);
                ds.DrawLine(5f, -8.7f, 11.5f, -10f, color, 2.6f, _round);
                ds.FillCircle(0f, 0f, 2.2f, color);
                break;
            case SmartKey.Menu:
                ds.DrawLine(-13f, -9f, 13f, -9f, color, 2.8f, _round);
                ds.DrawLine(-13f, 0f, 13f, 0f, color, 2.8f, _round);
                ds.DrawLine(-13f, 9f, 13f, 9f, color, 2.8f, _round);
                break;
        }
    }

    // ------------------------------------------------------------------------------- helpers

    private readonly struct TransformScope : IDisposable
    {
        private readonly CanvasDrawingSession _ds;
        private readonly Matrix3x2 _saved;

        public TransformScope(CanvasDrawingSession ds, Matrix3x2 local)
        {
            _ds = ds;
            _saved = ds.Transform;
            ds.Transform = local * _saved;
        }

        public void Dispose() => _ds.Transform = _saved;
    }

    private static TransformScope Place(CanvasDrawingSession ds, float cx, float cy, float scale) =>
        new(ds, Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(cx, cy));

    private static CanvasGeometry BuildBell(ICanvasResourceCreator rc)
    {
        using var pb = new CanvasPathBuilder(rc);
        pb.BeginFigure(-12f, 8f);
        pb.AddLine(-9f, 4f);
        pb.AddCubicBezier(new Vector2(-9f, -4f), new Vector2(-7f, -11f), new Vector2(0f, -11f));
        pb.AddCubicBezier(new Vector2(7f, -11f), new Vector2(9f, -4f), new Vector2(9f, 4f));
        pb.AddLine(12f, 8f);
        pb.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(pb);
    }

    private static CanvasGeometry BuildGear(ICanvasResourceCreator rc)
    {
        const int teeth = 8;
        var pts = new Vector2[teeth * 4];
        for (var i = 0; i < teeth; i++)
        {
            var a = i * MathF.Tau / teeth;
            var half = MathF.Tau / teeth;
            pts[i * 4 + 0] = Polar(11.5f, a - half * 0.36f);
            pts[i * 4 + 1] = Polar(15.5f, a - half * 0.2f);
            pts[i * 4 + 2] = Polar(15.5f, a + half * 0.2f);
            pts[i * 4 + 3] = Polar(11.5f, a + half * 0.36f);
        }
        return CanvasGeometry.CreatePolygon(rc, pts);
    }

    private static CanvasGeometry BuildPerson(ICanvasResourceCreator rc)
    {
        var head = CanvasGeometry.CreateCircle(rc, 0f, -11f, 4.8f);
        using var pb = new CanvasPathBuilder(rc);
        pb.BeginFigure(-5f, -4.5f);
        pb.AddLine(5f, -4.5f);
        pb.AddCubicBezier(new Vector2(6.8f, -4.5f), new Vector2(7.4f, -3f), new Vector2(7.2f, -1f));
        pb.AddLine(4f, 16f);
        pb.AddLine(-4f, 16f);
        pb.AddLine(-7.2f, -1f);
        pb.AddCubicBezier(new Vector2(-7.4f, -3f), new Vector2(-6.8f, -4.5f), new Vector2(-5f, -4.5f));
        pb.EndFigure(CanvasFigureLoop.Closed);
        var body = CanvasGeometry.CreatePath(pb);
        var person = head.CombineWith(body, Matrix3x2.Identity, CanvasGeometryCombine.Union);
        head.Dispose();
        body.Dispose();
        return person;
    }

    private static CanvasGeometry BuildHand(ICanvasResourceCreator rc)
    {
        using var pb = new CanvasPathBuilder(rc);
        pb.BeginFigure(-2.5f, -12f);
        pb.AddCubicBezier(new Vector2(-2.5f, -15f), new Vector2(2.5f, -15f), new Vector2(2.5f, -12f));
        pb.AddLine(2.5f, -3f);
        pb.AddLine(9f, -2f);
        pb.AddCubicBezier(new Vector2(11f, -1.5f), new Vector2(11f, 0f), new Vector2(10.5f, 2f));
        pb.AddLine(8.5f, 11f);
        pb.AddLine(-5f, 13f);
        pb.AddLine(-10f, 3f);
        pb.AddCubicBezier(new Vector2(-11f, 0f), new Vector2(-8f, -1f), new Vector2(-6f, 1f));
        pb.AddLine(-2.5f, 3f);
        pb.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(pb);
    }

    private static CanvasGeometry BuildSpeaker(ICanvasResourceCreator rc) => CanvasGeometry.CreatePolygon(rc, new[]
    {
        new Vector2(-13f, -5f), new Vector2(-6f, -5f), new Vector2(3f, -12f),
        new Vector2(3f, 12f), new Vector2(-6f, 5f), new Vector2(-13f, 5f),
    });

    private static CanvasGeometry BuildEye(ICanvasResourceCreator rc)
    {
        using var pb = new CanvasPathBuilder(rc);
        pb.BeginFigure(-15f, 0f);
        pb.AddCubicBezier(new Vector2(-8f, -11f), new Vector2(8f, -11f), new Vector2(15f, 0f));
        pb.AddCubicBezier(new Vector2(8f, 11f), new Vector2(-8f, 11f), new Vector2(-15f, 0f));
        pb.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(pb);
    }

    private static CanvasGeometry BuildBowTie(ICanvasResourceCreator rc)
    {
        using var pb = new CanvasPathBuilder(rc);
        pb.BeginFigure(-12f, -10f);
        pb.AddLine(12f, 10f);
        pb.AddLine(12f, -10f);
        pb.AddLine(-12f, 10f);
        pb.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(pb);
    }

    private static CanvasGeometry BuildArc(ICanvasResourceCreator rc, float cx, float cy, float r, float startDeg, float sweepDeg)
    {
        using var pb = new CanvasPathBuilder(rc);
        var a0 = startDeg * MathF.PI / 180f;
        pb.BeginFigure(cx + r * MathF.Cos(a0), cy + r * MathF.Sin(a0));
        pb.AddArc(new Vector2(cx, cy), r, r, a0, sweepDeg * MathF.PI / 180f);
        pb.EndFigure(CanvasFigureLoop.Open);
        return CanvasGeometry.CreatePath(pb);
    }

    private static CanvasGeometry BuildWifi(ICanvasResourceCreator rc)
    {
        using var pb = new CanvasPathBuilder(rc);
        var a0 = -135f * MathF.PI / 180f;
        var sweep = 90f * MathF.PI / 180f;
        foreach (var r in new[] { 7.5f, 14f, 20.5f })
        {
            pb.BeginFigure(r * MathF.Cos(a0), 10f + r * MathF.Sin(a0));
            pb.AddArc(new Vector2(0f, 10f), r, r, a0, sweep);
            pb.EndFigure(CanvasFigureLoop.Open);
        }
        return CanvasGeometry.CreatePath(pb);
    }

    private static Vector2 Polar(float r, float a) => new(r * MathF.Cos(a), r * MathF.Sin(a));

    private void DisposeGeometry()
    {
        _bell?.Dispose();
        _gear?.Dispose();
        _person?.Dispose();
        _hand?.Dispose();
        _speaker?.Dispose();
        _eye?.Dispose();
        _bowTie?.Dispose();
        _relearn?.Dispose();
        _power?.Dispose();
        _wifi?.Dispose();
    }

    public void Dispose()
    {
        DisposeGeometry();
        _round.Dispose();
    }
}
