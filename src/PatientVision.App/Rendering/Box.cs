using System.Numerics;
using Windows.Foundation;

namespace PatientVision.App.Rendering;

/// <summary>Axis-aligned rectangle in design pixels (x0, y0) – (x1, y1).</summary>
public readonly record struct Box(float X0, float Y0, float X1, float Y1)
{
    public float Width => X1 - X0;
    public float Height => Y1 - Y0;
    public float CenterX => (X0 + X1) * 0.5f;
    public float CenterY => (Y0 + Y1) * 0.5f;

    public bool Contains(Vector2 p) => p.X >= X0 && p.X < X1 && p.Y >= Y0 && p.Y < Y1;

    public Box Inset(float d) => new(X0 + d, Y0 + d, X1 - d, Y1 - d);

    public Box Inset(float dx, float dy) => new(X0 + dx, Y0 + dy, X1 - dx, Y1 - dy);

    public Rect ToRect() => new(X0, Y0, Width, Height);

    /// <summary>Box from screen fractions (fx = x / 1080, fy = y / 1840).</summary>
    public static Box F(double fx0, double fy0, double fx1, double fy1) =>
        new(MonitorLayout.X(fx0), MonitorLayout.Y(fy0), MonitorLayout.X(fx1), MonitorLayout.Y(fy1));
}
