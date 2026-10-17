using Microsoft.Graphics.Canvas;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;
using L = PatientVision.App.Rendering.MonitorLayout;
using P = PatientVision.App.Rendering.MonitorPalette;

namespace PatientVision.App.Rendering;

/// <summary>
/// Header bar (section B): patient category, status line (care unit), bed, patient name, the top
/// alarm message, the alarm-audio indicator, link (wifi) and battery icons and the clock.
/// </summary>
public sealed class HeaderRenderer
{
    public void Draw(CanvasDrawingSession ds, MonitorState s, DateTime now, TextCache t, IconPainter icons, AlarmVisuals alarms)
    {
        var h = L.Header;
        ds.FillRectangle(h.ToRect(), P.HeaderBackground);
        ds.FillRectangle(h.X0, h.Y1 - L.HeaderEdgeHeight, h.Width, L.HeaderEdgeHeight, P.HeaderEdge);

        // Patient category: person icon and pill.
        icons.Person(ds, L.PersonIcon, P.PersonIcon);
        var pill = L.CategoryPill;
        ds.FillRoundedRectangle(pill.ToRect(), 3f, 3f, P.CategoryPill);
        var category = s.Patient.Category switch
        {
            PatientCategory.Pediatric => Strings.S("category_pediatric", "Pedi"),
            PatientCategory.Neonatal => Strings.S("category_neonatal", "Neo"),
            _ => Strings.S("category_adult", "Adult"),
        };
        t.Draw(ds, category, L.CategoryPillText, pill.CenterX, pill.Y1 - 3.5f, P.CategoryPillText, TextAlign.Center, pill.Width - 2f);

        t.Draw(ds, s.Patient.Unit, L.StatusText, L.StatusX, L.StatusBaseline, P.HeaderText, TextAlign.Left, L.StatusMaxWidth);
        t.Draw(ds, s.Patient.Bed, L.BedText, L.BedX, L.BedBaseline, P.HeaderText, TextAlign.Left, L.NameX - L.BedX - 12f);
        t.Draw(ds, s.Patient.Name, L.NameText, L.NameX, L.NameBaseline, P.HeaderText, TextAlign.Left, L.NameMaxWidth);

        DrawAlarm(ds, t, alarms);
        DrawAudio(ds, s, t, icons);

        icons.Wifi(ds, L.Wifi, s.Link.ConnectedClients > 0 ? P.WifiOn : P.WifiOff);
        icons.Battery(ds, L.Battery, s.Link.BatteryPercent);
        DrawClock(ds, s, now, t);
    }

    private static void DrawAlarm(CanvasDrawingSession ds, TextCache t, AlarmVisuals alarms)
    {
        if (alarms.Top is not { } top) return;
        var (bg, fg) = top.Priority switch
        {
            AlarmPriority.High => (P.AlarmHigh, P.AlarmHighText),
            AlarmPriority.Medium => (P.AlarmMedium, P.AlarmMediumText),
            _ => (P.AlarmInop, P.AlarmInopText),
        };
        var area = L.AlarmBox;
        var more = alarms.MoreCount > 0;
        var maxBox = area.Width - (more ? L.AlarmCountWidth : 0f);
        var message = alarms.Message(top);
        var m = t.Measure(message, L.AlarmText);
        const float pad = 10f;
        var boxW = Math.Min(m.Advance + pad * 2f, maxBox);
        ds.FillRoundedRectangle(area.X0, area.Y0, boxW, area.Height, 3f, 3f, bg);
        var baseline = area.CenterY + L.AlarmText.Size * MonitorFonts.CapHeight * 0.5f;
        t.Draw(ds, message, L.AlarmText, area.X0 + pad, baseline, fg, TextAlign.Left, boxW - pad * 2f);
        if (more)
        {
            var cx = area.X0 + boxW + L.AlarmCountWidth * 0.5f + 2f;
            ds.FillRoundedRectangle(cx - L.AlarmCountWidth * 0.5f + 3f, area.Y0 + 6f, L.AlarmCountWidth - 6f, area.Height - 12f, 3f, 3f, P.Dim(bg, 0.7f));
            var cb = area.CenterY + L.AlarmCountText.Size * MonitorFonts.CapHeight * 0.5f;
            t.Draw(ds, ValueText.PlusCount(alarms.MoreCount), L.AlarmCountText, cx, cb, fg, TextAlign.Center);
        }
    }

    private static void DrawAudio(CanvasDrawingSession ds, MonitorState s, TextCache t, IconPainter icons)
    {
        if (s.AlarmAudio == AlarmAudioState.Normal) return;
        var b = L.AudioBell;
        var color = s.AlarmAudio == AlarmAudioState.Off ? P.AlarmHigh : P.HeaderText;
        icons.Bell(ds, b.CenterX, b.CenterY, b.Height * 1.1f, color, crossed: true);
        if (s.AlarmAudio == AlarmAudioState.Paused)
            t.Draw(ds, ValueText.MinSec(s.AlarmPauseRemaining), L.AudioCountdownText, L.AudioCountdownX, L.AudioCountdownBaseline, P.HeaderText);
    }

    private static void DrawClock(CanvasDrawingSession ds, MonitorState s, DateTime now, TextCache t)
    {
        var use24 = s.Settings.Use24HourClock;
        var digits = ValueText.Clock(now, use24);
        if (use24)
        {
            t.Draw(ds, digits, L.ClockDigits, L.ClockRight, L.ClockBaseline, P.Clock, TextAlign.Right);
            return;
        }
        var ampm = now.Hour < 12 ? Strings.S("clock_am", "AM") : Strings.S("clock_pm", "PM");
        var w = t.Draw(ds, ampm, L.ClockAmPm, L.ClockRight, L.ClockBaseline, P.Clock, TextAlign.Right);
        t.Draw(ds, digits, L.ClockDigits, L.ClockRight - w - L.ClockAmPmGap, L.ClockBaseline, P.Clock, TextAlign.Right);
    }
}
