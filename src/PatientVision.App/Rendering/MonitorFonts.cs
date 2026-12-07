using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;

namespace PatientVision.App.Rendering;

public enum FontWeightKind { Regular, Medium, Bold }

/// <summary>
/// One text style of the monitor: Roboto at <see cref="Size"/> design px (em), drawn with a
/// horizontal scale of <see cref="ScaleX"/> to emulate the concept's condensed face (Compose:
/// TextGeometricTransform(scaleX)). Instances are compared by reference (cache keys).
/// </summary>
public sealed class TextStyle
{
    public TextStyle(float size, FontWeightKind weight = FontWeightKind.Regular, float scaleX = MonitorFonts.LabelCondense,
        float tracking = 0f)
    {
        Size = size;
        Weight = weight;
        ScaleX = scaleX;
        Tracking = tracking;
    }

    /// <summary>Font size (em) in design px.</summary>
    public float Size { get; }

    public FontWeightKind Weight { get; }

    public float ScaleX { get; }

    /// <summary>Extra advance after every character but the last, in em, before the horizontal
    /// scale (Compose: letterSpacing = Tracking.em on the unscaled text).</summary>
    public float Tracking { get; }

    private TextStyle? _reduced;

    /// <summary>Same style at 55 % size, used for "-?-" in place of a big numeric. One instance even when the UI
    /// thread and <see cref="MonitorTextFormats"/>' pool thread ask at once, since formats are keyed by instance.</summary>
    public TextStyle Reduced =>
        LazyInitializer.EnsureInitialized(ref _reduced, () => new TextStyle(Size * 0.55f, Weight, ScaleX, Tracking));

    /// <summary>Numeric value style: Roboto Regular, numeric condense and tracking.</summary>
    public static TextStyle Numeric(float size, float scaleX = MonitorFonts.NumericCondense,
        float tracking = MonitorFonts.NumericTracking) =>
        new(size, FontWeightKind.Regular, scaleX, tracking);
}

/// <summary>
/// Font family resolution for Win2D in an unpackaged app. The bundled Roboto files are tried
/// first (absolute path + "#Roboto", then file URI, then ms-appx), each verified by drawing a probe
/// layout and checking which face DirectWrite actually used; then an installed Roboto, Bahnschrift
/// and finally Segoe UI.
/// </summary>
public static class MonitorFonts
{
    /// <summary>Horizontal scale of every numeric value. Calibrated on the concept's big digits:
    /// glyph width / height gives 0.78; the digit pitch then needs <see cref="NumericTracking"/>.</summary>
    public const float NumericCondense = 0.78f;

    /// <summary>Letter spacing of numeric values in em (the concept face has tighter side bearings).</summary>
    public const float NumericTracking = -0.048f;

    /// <summary>Horizontal scale of bracketed mean values ("(85)"): the concept draws them wider.</summary>
    public const float MeanCondense = 0.93f;

    /// <summary>Horizontal scale of labels, units, limits and SmartKey captions.</summary>
    public const float LabelCondense = 0.86f;

    /// <summary>Roboto cap height and digit height as a fraction of the em.</summary>
    public const float CapHeight = 0.711f;

    private static readonly string[] Files = { "Roboto-Regular.ttf", "Roboto-Medium.ttf", "Roboto-Bold.ttf" };
    private static readonly string[] Families = new string[3];
    private static bool _resolved;

    /// <summary>Human-readable outcome of the resolution, for diagnostics.</summary>
    public static string Description { get; private set; } = "unresolved";

    public static string Family(FontWeightKind weight) => Families[(int)weight] ?? "Segoe UI";

    public static Windows.UI.Text.FontWeight Weight(FontWeightKind weight) => new()
    {
        Weight = weight switch { FontWeightKind.Medium => (ushort)500, FontWeightKind.Bold => (ushort)700, _ => (ushort)400 },
    };

    /// <summary>Resolve once per process (needs a device for the probe layout). Called by
    /// <see cref="MonitorTextFormats"/> on a pool thread, never during a draw: probing a bundled file looks it up
    /// through StorageFile, which must not wait on the UI thread.</summary>
    public static void EnsureResolved(ICanvasResourceCreator rc)
    {
        if (_resolved) return;
        _resolved = true;
        var dir = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts");
        var parts = new List<string>();
        for (var i = 0; i < Files.Length; i++)
        {
            var weight = (FontWeightKind)i;
            var file = Path.Combine(dir, Files[i]);
            var candidates = new List<string>();
            if (File.Exists(file))
            {
                candidates.Add(file + "#Roboto");
                candidates.Add(new Uri(file).AbsoluteUri + "#Roboto");
            }
            candidates.Add("ms-appx:///Assets/Fonts/" + Files[i] + "#Roboto");
            candidates.Add("Roboto");

            string? chosen = null;
            foreach (var c in candidates)
            {
                if (Probe(rc, c, weight, "Roboto")) { chosen = c; break; }
            }
            if (chosen == null)
            {
                chosen = Probe(rc, "Bahnschrift", weight, "Bahnschrift") ? "Bahnschrift" : "Segoe UI";
            }
            Families[i] = chosen;
            parts.Add($"{weight}={chosen}");
        }
        Description = string.Join(", ", parts);
    }

    private static bool Probe(ICanvasResourceCreator rc, string family, FontWeightKind weight, string expect)
    {
        try
        {
            using var format = new CanvasTextFormat
            {
                FontFamily = family,
                FontSize = 40,
                FontWeight = Weight(weight),
                WordWrapping = CanvasWordWrapping.NoWrap,
            };
            using var layout = new CanvasTextLayout(rc, "60", format, 400, 100);
            var probe = new FaceProbe();
            layout.DrawToTextRenderer(probe, Vector2.Zero);
            return probe.FamilyNames.Any(n => n.Contains(expect, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Text renderer that only records which font face DirectWrite picked.</summary>
    private sealed partial class FaceProbe : ICanvasTextRenderer
    {
        public List<string> FamilyNames { get; } = new();

        public float Dpi => 96f;

        public bool PixelSnappingDisabled => true;

        public Matrix3x2 Transform => Matrix3x2.Identity;

        public void DrawGlyphRun(Vector2 point, CanvasFontFace fontFace, float fontSize, CanvasGlyph[] glyphs,
            bool isSideways, uint bidiLevel, object brush, CanvasTextMeasuringMode measuringMode, string localeName,
            string textString, int[] clusterMapIndices, uint characterIndex, CanvasGlyphOrientation glyphOrientation)
        {
            foreach (var name in fontFace.FamilyNames.Values) FamilyNames.Add(name);
        }

        public void DrawStrikethrough(Vector2 point, float strikethroughWidth, float strikethroughThickness,
            float strikethroughOffset, CanvasTextDirection textDirection, object brush,
            CanvasTextMeasuringMode textMeasuringMode, string localeName, CanvasGlyphOrientation glyphOrientation)
        {
        }

        public void DrawUnderline(Vector2 point, float underlineWidth, float underlineThickness, float underlineOffset,
            float runHeight, CanvasTextDirection textDirection, object brush, CanvasTextMeasuringMode textMeasuringMode,
            string localeName, CanvasGlyphOrientation glyphOrientation)
        {
        }

        public void DrawInlineObject(Vector2 baselineOrigin, ICanvasTextInlineObject inlineObject, bool isSideways,
            bool isRightToLeft, object brush, CanvasGlyphOrientation glyphOrientation)
        {
        }
    }
}
