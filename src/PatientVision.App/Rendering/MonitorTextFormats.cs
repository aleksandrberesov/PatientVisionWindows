using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;

namespace PatientVision.App.Rendering;

/// <summary>
/// Process-wide <see cref="CanvasTextFormat"/>s of the monitor's text styles, realized on a pool thread and never
/// during a draw.
/// </summary>
/// <remarks>
/// The bundled Roboto is passed to Win2D as "path#Roboto". Win2D resolves such a family through
/// <c>StorageFile.GetFileFromPathAsync</c> every time it realizes a format (on the first layout made from it), and in
/// this unpackaged app that is a brokered COM call: the calling thread waits with a message-pumping wait. On the UI
/// thread inside <c>CanvasControl.Draw</c>, which runs within the XAML render tick, that wait can dispatch XAML's own
/// timer; XAML treats the re-entered tick as fatal and fails fast with 0xC000027B (E_UNEXPECTED). A pool thread is in
/// the MTA, where the same wait pumps nothing.
/// </remarks>
public static class MonitorTextFormats
{
    private static readonly ConcurrentDictionary<TextStyle, CanvasTextFormat> Realized = new();
    private static readonly object Gate = new();
    private static readonly HashSet<TextStyle> Queued = new();   // under Gate
    private static Task _tail = Task.CompletedTask;               // under Gate: one style at a time, in order
    private static bool _started;                                 // under Gate

    /// <summary>
    /// Starts, once per process, resolving the monitor fonts and realizing every style declared in
    /// <see cref="MonitorLayout"/> (and its reduced variant), so the first frames rarely have to wait for one.
    /// </summary>
    public static void Warm()
    {
        lock (Gate)
        {
            if (_started) return;
            _started = true;

            _tail = Task.Run(() => MonitorFonts.EnsureResolved(CanvasDevice.GetSharedDevice()));
            foreach (var style in DeclaredStyles())
            {
                EnqueueLocked(style);
                EnqueueLocked(style.Reduced);
            }
        }
    }

    /// <summary>
    /// Completes once the fonts are resolved and every style queued so far is realized. Only for one-shot offscreen
    /// renders (snapshot, goldens) that must not draw a style in the fallback system font; never wait on it inside a
    /// draw handler.
    /// </summary>
    public static Task WhenWarm()
    {
        lock (Gate)
        {
            Warm();
            return _tail;
        }
    }

    /// <summary>
    /// The realized format of <paramref name="style"/>, or false while it is still being prepared; the style is then
    /// queued, and the caller draws this frame with a system font.
    /// </summary>
    public static bool TryGet(TextStyle style, out CanvasTextFormat format)
    {
        if (Realized.TryGetValue(style, out format!)) return true;

        lock (Gate)
        {
            if (!_started) Warm();
            EnqueueLocked(style);
        }
        return false;
    }

    /// <summary>A format for <paramref name="style"/> in a system font, which Win2D realizes without file lookups.</summary>
    public static CanvasTextFormat CreateSystemFormat(TextStyle style) => Create(style, "Segoe UI");

    private static void EnqueueLocked(TextStyle style)
    {
        if (Realized.ContainsKey(style) || !Queued.Add(style)) return;
        _tail = _tail.ContinueWith(_ => Realize(style), CancellationToken.None,
            TaskContinuationOptions.None, TaskScheduler.Default);
    }

    private static void Realize(TextStyle style)
    {
        // Any layout made from a format makes Win2D realize its DirectWrite format, file lookup included; the
        // realized format is cached in the CanvasTextFormat, so layouts made later on the UI thread reuse it.
        var format = Create(style, MonitorFonts.Family(style.Weight));
        try
        {
            using var _ = new CanvasTextLayout(CanvasDevice.GetSharedDevice(), "0", format, 0f, 0f);
        }
        catch (Exception)
        {
            format.Dispose();
            format = CreateSystemFormat(style);
        }
        Realized[style] = format;
    }

    private static CanvasTextFormat Create(TextStyle style, string family) => new()
    {
        FontFamily = family,
        FontSize = style.Size,
        FontWeight = MonitorFonts.Weight(style.Weight),
        WordWrapping = CanvasWordWrapping.NoWrap,
        HorizontalAlignment = CanvasHorizontalAlignment.Left,
        VerticalAlignment = CanvasVerticalAlignment.Top,
    };

    private static IEnumerable<TextStyle> DeclaredStyles() =>
        typeof(MonitorLayout).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(TextStyle))
            .Select(f => (TextStyle?)f.GetValue(null))
            .OfType<TextStyle>();
}
