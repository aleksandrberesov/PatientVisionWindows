using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using PatientVision.Core.Localization;
using Windows.UI;
using L = PatientVision.App.Rendering.MonitorLayout;
using P = PatientVision.App.Rendering.MonitorPalette;

namespace PatientVision.App.Rendering;

/// <summary>
/// SmartKey bar (section E): a tall Standby key on the left, two rows of six keys, a tall Menu key
/// on the right. Tiles are rounded with a vertical gradient; the pressed key is drawn darker and
/// inset. The bar is cached as a bitmap (<see cref="LayerCache"/>). Also owns the key hit areas.
/// </summary>
public sealed class SmartKeyBar : IDisposable
{
    private readonly (SmartKey Key, Box Tile, string LabelKey, string Fallback)[] _keys;
    private CanvasDevice? _device;
    private CanvasLinearGradientBrush? _normal;
    private CanvasLinearGradientBrush? _pressed;
    private readonly LayerCache _cache = new(L.SmartKeyArea);

    public SmartKeyBar()
    {
        var e = L.KeyColumnEdges;
        var half = L.KeyGap * 0.5f;
        Box Tile(int col, float y0, float y1) => new(e[col] + half, y0 + half, e[col + 1] - half, y1 - half);
        var top = L.KeyRow1Top;
        var mid = L.KeyRowSplit;
        var bottom = L.KeyRow2Bottom;
        _keys = new[]
        {
            (SmartKey.Standby, Tile(0, top, bottom), "sk_standby", "Standby"),
            (SmartKey.NbpStartStop, Tile(1, top, mid), "sk_nbp_start_stop", "NBP Start/Stop"),
            (SmartKey.DrugCalc, Tile(2, top, mid), "sk_drug_calc", "Drug Calc"),
            (SmartKey.ZeroIbp, Tile(3, top, mid), "sk_zero_ibp", "Zero IBP"),
            (SmartKey.MarkEvent, Tile(4, top, mid), "sk_mark_event", "Mark Event"),
            (SmartKey.ScreenSetup, Tile(5, top, mid), "sk_screen_setup", "Screen Setup"),
            (SmartKey.Review, Tile(6, top, mid), "sk_review", "Review"),
            (SmartKey.AlarmsReset, Tile(1, mid, bottom), "sk_alarms_reset", "Alarms Reset"),
            (SmartKey.AudioPause, Tile(2, mid, bottom), "sk_audio_pause", "Audio Pause"),
            (SmartKey.PrivacyMode, Tile(3, mid, bottom), "sk_privacy_mode", "Privacy Mode"),
            (SmartKey.VolumeSetup, Tile(4, mid, bottom), "sk_volume_setup", "Volume Setup"),
            (SmartKey.AlarmSetup, Tile(5, mid, bottom), "sk_alarm_setup", "Alarm Setup"),
            (SmartKey.ReLearn, Tile(6, mid, bottom), "sk_relearn", "Re-Learn"),
            (SmartKey.Menu, Tile(7, top, bottom), "sk_menu", "Menu"),
        };
    }

    /// <summary>Tile of a key in design coordinates.</summary>
    public Box TileOf(SmartKey key)
    {
        foreach (var k in _keys)
            if (k.Key == key) return k.Tile;
        return default;
    }

    public SmartKey? HitTest(Vector2 p)
    {
        if (!L.SmartKeyArea.Contains(p)) return null;
        foreach (var k in _keys)
            if (k.Tile.Contains(p)) return k.Key;
        return null;
    }

    /// <summary>
    /// Draw the bar; it is cached as a bitmap until the pressed key or the language changes, and redrawn every frame
    /// while a caption still has to be drawn in the fallback system font.
    /// </summary>
    public void Draw(CanvasDrawingSession ds, TextCache t, IconPainter icons, SmartKey? pressed)
    {
        var signature = ((long)(pressed.HasValue ? (int)pressed.Value + 1 : 0) << 32) ^ (uint)Strings.Current.GetHashCode();
        using (var ls = _cache.BeginRedraw(ds, signature))
        {
            if (ls != null)
            {
                var fallbacks = t.FallbackRuns;
                DrawKeys(ls, t, icons, pressed);
                // A caption drawn in the fallback font (its Roboto format still being realized off the UI thread) must
                // not stay in the cached bitmap: nothing else redraws the bar until a key is pressed.
                if (t.FallbackRuns != fallbacks) _cache.Invalidate();
            }
        }
        _cache.Present(ds);
    }

    private void DrawKeys(CanvasDrawingSession ds, TextCache t, IconPainter icons, SmartKey? pressed)
    {
        EnsureBrushes(ds);
        ds.FillRectangle(L.SmartKeyArea.ToRect(), P.SmartKeyArea);
        foreach (var (key, tile, labelKey, fallback) in _keys)
        {
            var isPressed = pressed == key;
            var brush = isPressed ? _pressed! : _normal!;
            brush.StartPoint = new Vector2(tile.X0, tile.Y0);
            brush.EndPoint = new Vector2(tile.X0, tile.Y1);
            ds.FillRoundedRectangle(tile.ToRect(), L.KeyRadius, L.KeyRadius, brush);
            if (isPressed)
                ds.DrawRoundedRectangle(tile.Inset(1f).ToRect(), L.KeyRadius, L.KeyRadius, P.Black, 2f);
            else
                ds.DrawLine(tile.X0 + L.KeyRadius, tile.Y0 + 0.75f, tile.X1 - L.KeyRadius, tile.Y0 + 0.75f, P.SmartKeyEdge, 1.5f);

            var tall = key is SmartKey.Standby or SmartKey.Menu;
            var shift = isPressed ? 1.5f : 0f;
            var drop = !tall && tile.Y0 > L.KeyRowSplit - 1f ? L.KeyRow2Drop : 0f;
            var iconY = tile.Y0 + tile.Height * (tall ? L.TallKeyIconCenterRel : L.KeyIconCenterRel) + shift + drop;
            var labelY = tile.Y0 + tile.Height * (tall ? L.TallKeyLabelBaselineRel : L.KeyLabelBaselineRel) + shift + drop;
            var (iconColor, labelColor) = key switch
            {
                SmartKey.AlarmsReset => (P.SmartKeyIcon, P.AlarmsResetLabel),
                SmartKey.AudioPause => (P.AudioPauseIcon, P.AudioPauseLabel),
                _ => (P.SmartKeyIcon, P.SmartKeyLabel),
            };
            if (isPressed)
            {
                iconColor = P.Dim(iconColor, 0.8f);
                labelColor = P.Dim(labelColor, 0.8f);
            }
            icons.SmartKeyIcon(ds, key, tile.CenterX + shift, iconY, tall ? L.TallKeyIconSize : L.KeyIconSize, iconColor);
            t.Draw(ds, Strings.S(labelKey, fallback), L.KeyLabel, tile.CenterX + shift, labelY, labelColor,
                TextAlign.Center, tile.Width - 10f);
        }
    }

    private void EnsureBrushes(CanvasDrawingSession ds)
    {
        var device = ds.Device;
        if (ReferenceEquals(device, _device)) return;
        DisposeBrushes();
        _device = device;
        _normal = new CanvasLinearGradientBrush(device, P.SmartKeyTop, P.SmartKeyBottom);
        _pressed = new CanvasLinearGradientBrush(device, P.SmartKeyPressedTop, P.SmartKeyPressedBottom);
    }

    private void DisposeBrushes()
    {
        _normal?.Dispose();
        _pressed?.Dispose();
    }

    public void Dispose()
    {
        DisposeBrushes();
        _cache.Dispose();
    }
}
