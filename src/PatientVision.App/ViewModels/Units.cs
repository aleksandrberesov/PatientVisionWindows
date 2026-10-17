using PatientVision.Core.Localization;

namespace PatientVision.App.ViewModels;

/// <summary>Localized measurement units of the setup dialogs.</summary>
public static class Units
{
    public static string Bpm => Strings.S("setup_unit_bpm", "bpm");
    public static string PerMin => Strings.S("setup_unit_per_min", "/min");
    public static string BreathsPerMin => Strings.S("setup_unit_rpm", "rpm");
    public static string Percent => "%";
    public static string MmHg => Strings.S("setup_unit_mmhg", "mmHg");
    public static string CmH2O => Strings.S("setup_unit_cmh2o", "cmH2O");
    public static string Ml => Strings.S("setup_unit_ml", "ml");
    public static string LPerMin => Strings.S("setup_unit_l_min", "l/min");
    public static string LPerMinM2 => Strings.S("setup_unit_l_min_m2", "l/min/m²");
    public static string Svr => Strings.S("setup_unit_svr", "dyn·s/cm⁵");
    public static string Celsius => "°C";
    public static string Years => Strings.S("setup_unit_years", "years");
    public static string Kg => Strings.S("setup_unit_kg", "kg");
    public static string Cm => Strings.S("setup_unit_cm", "cm");
    public static string MmPerSec => Strings.S("setup_unit_mm_s", "mm/s");
}
