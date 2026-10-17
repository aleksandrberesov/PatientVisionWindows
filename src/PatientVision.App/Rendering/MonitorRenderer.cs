using System.Numerics;
using Microsoft.Graphics.Canvas;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;
using PatientVision.Core.Waveforms;
using L = PatientVision.App.Rendering.MonitorLayout;
using P = PatientVision.App.Rendering.MonitorPalette;

namespace PatientVision.App.Rendering;

/// <summary>
/// Draws the whole monitor screen in a fixed portrait design space (DesignWidth x DesignHeight).
/// The host scales that space uniformly to the window (letterboxed), so geometry never reflows.
/// Layout: <see cref="MonitorLayout"/>; colours: <see cref="MonitorPalette"/>; contract:
/// docs\spec\visual-spec.md.
/// </summary>
public sealed class MonitorRenderer : IDisposable
{
    public const float DesignWidth = 1080f;
    public const float DesignHeight = 1840f;

    private readonly TextCache _text = new();
    private readonly IconPainter _icons = new();
    private readonly AlarmVisuals _alarms = new();
    private readonly WaveformRenderer _waves = new();
    private readonly HeaderRenderer _header = new();
    private readonly NumericsRenderer _numerics = new();
    private readonly BottomPanelRenderer _bottom = new();
    private readonly SmartKeyBar _keys = new();

    private static readonly (Box Box, string Key)[] ParameterAreas =
    {
        (L.HrBlock, "hr"), (L.Spo2Block, "spo2"), (L.AbpBlock, "abp"), (L.CvpBlock, "cvp"),
        (L.PapBlock, "pap"), (L.PawBlock, "paw"), (L.FlowBlock, "flow"), (L.Co2Block, "co2"),
        (L.CcoBlock, "cco"), (L.NbpBlock, "nbp"), (L.TempBlock, "temp"), (L.Svo2Block, "svo2"),
    };

    /// <summary>SmartKey currently held down (drawn pressed).</summary>
    public SmartKey? PressedKey { get; set; }

    /// <summary>Advance every wave row's sweep trace from the engine rings.</summary>
    public void Update(double dtSeconds, IWaveformSource waves, MonitorState state) => _waves.Update(waves, state);

    /// <summary>Draw one frame in design coordinates. <paramref name="animationTime"/> drives blinking.</summary>
    public void Draw(CanvasDrawingSession ds, MonitorState state, DateTime now, double animationTime)
    {
        _text.BeginFrame(ds);
        _icons.BeginFrame(ds);
        if (state.Settings.Frozen || !state.Settings.Running) _waves.Hold();

        if (state.Settings.Standby)
        {
            DrawStandby(ds, state);
            return;
        }

        _alarms.Update(state, animationTime);
        ds.FillRectangle(0f, 0f, DesignWidth, DesignHeight, P.WaveBackground);

        if (state.Settings.PrivacyMode)
        {
            _header.Draw(ds, state, now, _text, _icons, _alarms);
            _text.Draw(ds, Strings.S("privacy_mode", "Privacy Mode"), L.PrivacyText, DesignWidth * 0.5f,
                L.PrivacyBaseline, P.HeaderText, TextAlign.Center);
            return;
        }

        ds.FillRectangle(L.NumericsColumn.ToRect(), P.NumericsBackground);
        _header.Draw(ds, state, now, _text, _icons, _alarms);
        _bottom.Draw(ds, state, _text, _icons, _alarms);
        _waves.Draw(ds, state, _text);
        _numerics.Draw(ds, state, _text, _alarms, state.Settings.Use24HourClock);
        if (state.Settings.Frozen) DrawFrozen(ds);
        _keys.Draw(ds, _text, _icons, PressedKey);
    }

    /// <summary>SmartKey under a point in design coordinates, or null.</summary>
    public SmartKey? HitTestSmartKey(Vector2 designPoint) => _keys.HitTest(designPoint);

    /// <summary>Parameter block under a point ("hr", "spo2", "abp", "cvp", "pap", "paw", "flow",
    /// "co2", "cco", "nbp", "temp", "svo2"), or null. A wave row counts as its parameter's block
    /// (ECG rows -> "hr"). Used to open that parameter's setup.</summary>
    public string? HitTestParameter(Vector2 designPoint)
    {
        foreach (var (box, key) in ParameterAreas)
            if (box.Contains(designPoint)) return key;
        foreach (var row in _waves.Rows)
            if (row.Box.Contains(designPoint)) return row.ParamKey;
        return null;
    }

    /// <summary>Blank all traces and restart the sweeps (lead change, rhythm reload, unfreeze).</summary>
    public void ResetTraces() => _waves.Reset();

    private void DrawFrozen(CanvasDrawingSession ds)
    {
        var b = L.FrozenLabel;
        ds.FillRoundedRectangle(b.ToRect(), 3f, 3f, P.FrozenBox);
        _text.Draw(ds, Strings.S("waves_frozen", "Frozen"), L.FrozenText, b.CenterX,
            b.CenterY + L.FrozenText.Size * MonitorFonts.CapHeight * 0.5f, P.FrozenText, TextAlign.Center, b.Width - 8f);
    }

    private void DrawStandby(CanvasDrawingSession ds, MonitorState state)
    {
        ds.FillRectangle(0f, 0f, DesignWidth, DesignHeight, P.Black);
        var cx = DesignWidth * 0.5f;
        _text.Draw(ds, Strings.S("standby", "Standby"), L.StandbyTitle, cx, L.StandbyTitleBaseline, P.StandbyText, TextAlign.Center);
        _text.Draw(ds, state.Patient.Name, L.StandbyName, cx, L.StandbyNameBaseline, P.Dim(P.StandbyText, 0.8f), TextAlign.Center);
        _text.Draw(ds, state.Patient.Bed, L.StandbyName, cx, L.StandbyBedBaseline, P.Dim(P.StandbyText, 0.6f), TextAlign.Center);
        _keys.Draw(ds, _text, _icons, PressedKey);
    }

    public void Dispose()
    {
        _text.Dispose();
        _icons.Dispose();
        _waves.Dispose();
        _keys.Dispose();
    }
}
