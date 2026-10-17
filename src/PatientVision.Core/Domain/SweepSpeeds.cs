namespace PatientVision.Core.Domain;

/// <summary>
/// Nominal sweep speeds (mm/s, as labelled on a monitor) ↔ design pixels per second. The mapping is
/// anchored on the concept screen: its cardiac sweep is "25 mm/s" and its respiratory sweep "6.25 mm/s";
/// every other speed scales proportionally. Used by the protocol (monitor_settings) and the setup UI so
/// both agree.
/// </summary>
public static class SweepSpeeds
{
    public const double CardiacReferenceMmPerSec = 25.0;
    public const double CardiacReferencePxPerSec = 100.7;
    public const double RespReferenceMmPerSec = 6.25;
    public const double RespReferencePxPerSec = 29.5;

    /// <summary>Speeds offered in the setup UI, mm/s.</summary>
    public static readonly IReadOnlyList<double> CardiacOptionsMmPerSec = new[] { 6.25, 12.5, 25.0, 50.0 };
    public static readonly IReadOnlyList<double> RespOptionsMmPerSec = new[] { 3.125, 6.25, 12.5, 25.0 };

    public static double CardiacPxPerSec(double mmPerSec) => mmPerSec * CardiacReferencePxPerSec / CardiacReferenceMmPerSec;

    public static double RespPxPerSec(double mmPerSec) => mmPerSec * RespReferencePxPerSec / RespReferenceMmPerSec;

    public static double CardiacMmPerSec(double pxPerSec) => pxPerSec * CardiacReferenceMmPerSec / CardiacReferencePxPerSec;

    public static double RespMmPerSec(double pxPerSec) => pxPerSec * RespReferenceMmPerSec / RespReferencePxPerSec;
}
