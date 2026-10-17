using Windows.UI;

namespace PatientVision.App.Rendering;

/// <summary>
/// Every colour of the monitor screen. Values are the concept's "display target" colours
/// (docs\spec\visual-spec.md §3), tuned by eye against Concept\concept_rectified.png.
/// The Android port copies this table verbatim (ARGB hex).
/// </summary>
public static class MonitorPalette
{
    private static Color C(uint rgb, byte a = 255) =>
        Color.FromArgb(a, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    // ---- backgrounds -------------------------------------------------------------------------
    public static readonly Color WaveBackground = C(0x313E44);
    public static readonly Color NumericsBackground = C(0x2F3C42);
    public static readonly Color HeaderBackground = C(0x4E5A61);
    public static readonly Color HeaderEdge = C(0x414C52);
    public static readonly Color Separator = C(0x46555C);
    public static readonly Color SeparatorShadow = C(0x26343A);
    public static readonly Color EcgStatusBar = C(0x3A4C52);
    public static readonly Color NavyPanel = C(0x22385A);
    public static readonly Color NavyStrip = C(0x1B2D4B);
    public static readonly Color AccentLine = C(0xB8C2C8);
    public static readonly Color Black = C(0x000000);

    // ---- SmartKeys ---------------------------------------------------------------------------
    public static readonly Color SmartKeyArea = C(0x232B33);
    public static readonly Color SmartKeyTop = C(0x4E555D);
    public static readonly Color SmartKeyBottom = C(0x3F454D);
    public static readonly Color SmartKeyPressedTop = C(0x2A3036);
    public static readonly Color SmartKeyPressedBottom = C(0x343B42);
    public static readonly Color SmartKeyEdge = C(0x5A626A);
    public static readonly Color SmartKeyIcon = C(0xCDD5DD);
    public static readonly Color SmartKeyLabel = C(0xC4CCD4);
    public static readonly Color AlarmsResetLabel = C(0xC8E04A);
    public static readonly Color AlarmsResetTile = C(0xD4EA58);
    public static readonly Color AlarmsResetGlyph = C(0x2C3418);
    public static readonly Color AudioPauseLabel = C(0xF08040);
    public static readonly Color AudioPauseIcon = C(0xF06A3A);

    // ---- header ------------------------------------------------------------------------------
    public static readonly Color HeaderText = C(0xD7E2EA);
    public static readonly Color PersonIcon = C(0x58B8FF);
    public static readonly Color CategoryPill = C(0x2F6C9C);
    public static readonly Color CategoryPillText = C(0xCFE6F7);
    public static readonly Color WifiOn = C(0xE8F0F4);
    public static readonly Color WifiOff = C(0x74838A);
    public static readonly Color BatteryFill = C(0x58DD4A);
    public static readonly Color BatteryLow = C(0xFF5A3C);
    public static readonly Color BatteryEmpty = C(0x2A3438);
    public static readonly Color BatteryOutline = C(0x9AA6AC);
    public static readonly Color Clock = C(0xE0E8EE);

    // ---- parameters (numeric = wave colour) --------------------------------------------------
    public static readonly Color Ecg = C(0x34E04C);
    public static readonly Color Spo2 = C(0x22E6E6);
    public static readonly Color Abp = C(0xE8323F);
    public static readonly Color Cvp = C(0x82B6F0);
    public static readonly Color Pap = C(0xE6EE4E);
    public static readonly Color Paw = C(0xE2D6A0);
    public static readonly Color Flow = C(0x86A6CC);
    public static readonly Color Co2 = C(0xEAEE3E);
    public static readonly Color Cco = C(0xE8EE40);
    public static readonly Color Nbp = C(0xEBF0F4);
    public static readonly Color Temp = C(0xE6EEF6);
    public static readonly Color Svo2 = C(0xEEB0F6);
    public static readonly Color OtherBedBar = C(0x2ED062);
    public static readonly Color OtherBedBarText = C(0xEAFBEF);
    public static readonly Color OtherBedLabel = C(0xB4C2E2);
    public static readonly Color GearTile = C(0x34507E);
    public static readonly Color GearGlyph = C(0xC9E3FF);
    public static readonly Color Co2LabelText = C(0x1C2410);

    /// <summary>Secondary text (limits, units, prefixes) is the parameter colour at this brightness.</summary>
    public const float DimFactor = 0.62f;

    // ---- alarms ------------------------------------------------------------------------------
    public static readonly Color AlarmHigh = C(0xFF1A1A);
    public static readonly Color AlarmHighText = C(0xFFFFFF);
    public static readonly Color AlarmMedium = C(0xFFE000);
    public static readonly Color AlarmMediumText = C(0x000000);
    public static readonly Color AlarmInop = C(0x00E5FF);
    public static readonly Color AlarmInopText = C(0x000000);
    public static readonly Color FrozenBox = C(0x1A2428);
    public static readonly Color FrozenText = C(0xFFFFFF);
    public static readonly Color StandbyText = C(0xD7E2EA);

    /// <summary>Colour scaled towards black (alarm limits, units and other secondary text).</summary>
    public static Color Dim(Color c, float factor = DimFactor) =>
        Color.FromArgb(c.A, (byte)(c.R * factor), (byte)(c.G * factor), (byte)(c.B * factor));

    /// <summary>Linear blend a→b by t.</summary>
    public static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t),
        (byte)(a.R + (b.R - a.R) * t),
        (byte)(a.G + (b.G - a.G) * t),
        (byte)(a.B + (b.B - a.B) * t));
}
