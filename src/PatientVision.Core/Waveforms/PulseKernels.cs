namespace PatientVision.Core.Waveforms;

/// <summary>
/// Normalised single-beat pulse shapes (0 = diastolic floor, 1 = systolic peak) as functions of the
/// time since the pulse onset. Keyframes were measured on the concept rows (at 60/min) and are joined
/// by eased segments, so every shape is continuous with flat extrema. Pulses of consecutive beats are
/// summed, so an early beat starts from the run-off of the previous one and a pause runs down to the
/// floor. <c>s</c> scales the systolic timings with the cycle length (1 at 60/min).
/// </summary>
internal static class PulseKernels
{
    /// <summary>Pulse onset after the R peak (s).</summary>
    public const double PlethDelay = 0.22;
    public const double ArterialDelay = 0.15;
    public const double PulmonaryDelay = 0.10;

    /// <summary>Systolic time scale for a nominal cycle length.</summary>
    public static double TimeScale(double period) => Math.Pow(Math.Clamp(period, 0.3, 1.4), 0.55);

    /// <summary>Plethysmogram (concept row 3): steep upstroke, systolic peak, quick fall to a dicrotic
    /// shoulder, then a straight run-off reaching the floor at <paramref name="runoffEnd"/>.</summary>
    public static double Pleth(double tau, double s, double runoffEnd)
    {
        if (tau <= 0) return 0;
        double t1 = 0.20 * s, t2 = 0.42 * s, t3 = 0.50 * s, t4 = 0.58 * s;
        if (tau < t1) return EaseOut(tau / t1);
        if (tau < t2) return Lerp(1.0, 0.36, EaseInOut((tau - t1) / (t2 - t1)));
        if (tau < t3) return Lerp(0.36, 0.39, EaseInOut((tau - t2) / (t3 - t2)));
        if (tau < t4) return Lerp(0.39, 0.36, EaseInOut((tau - t3) / (t4 - t3)));
        var end = Math.Max(runoffEnd, t4 + 0.05);
        return tau < end ? 0.36 * (1.0 - (tau - t4) / (end - t4)) : 0;
    }

    /// <summary>Arterial pressure (concept row 4): steep upstroke from a slightly rounded foot, systolic
    /// peak, small notch and second hump (M-shaped top), then a fall that is steepest early and lands
    /// softly on the diastolic level ~0.6 s after the onset; flat afterwards.</summary>
    public static double Arterial(double tau, double s)
    {
        if (tau <= 0) return 0;
        double t1 = 0.16 * s, t2 = 0.215 * s, t3 = 0.28 * s, t4 = 0.62 * s;
        if (tau < t1) return Upstroke(tau / t1);
        if (tau < t2) return Lerp(1.0, 0.80, EaseInOut((tau - t1) / (t2 - t1)));
        if (tau < t3) return Lerp(0.80, 0.85, EaseInOut((tau - t2) / (t3 - t2)));
        return tau < t4 ? 0.85 * RunOff((tau - t3) / (t4 - t3)) : 0;
    }

    /// <summary>Pulmonary artery pressure (concept row 6): the arterial family with a slower rise, a
    /// longer notch plateau and a convex run-off to the diastolic level ~0.75 s after the onset.</summary>
    public static double Pulmonary(double tau, double s)
    {
        if (tau <= 0) return 0;
        double t1 = 0.18 * s, t2 = 0.25 * s, t3 = 0.33 * s, t4 = 0.75 * s;
        if (tau < t1) return Upstroke(tau / t1);
        if (tau < t2) return Lerp(1.0, 0.80, EaseInOut((tau - t1) / (t2 - t1)));
        if (tau < t3) return Lerp(0.80, 0.83, EaseInOut((tau - t2) / (t3 - t2)));
        return tau < t4 ? 0.83 * RunOff((tau - t3) / (t4 - t3)) : 0;
    }

    /// <summary>Pressure pulse of one chest compression (CPR), 0..1 over ~0.32 s.</summary>
    public static double Compression(double tau)
    {
        if (tau <= 0) return 0;
        if (tau < 0.12) return EaseInOut(tau / 0.12);
        return tau < 0.32 ? 1.0 - EaseInOut((tau - 0.12) / 0.20) : 0;
    }

    /// <summary>ECG artefact of one compression: large rounded swing with a small undershoot.</summary>
    public static double CompressionArtefact(double tau)
    {
        if (tau <= 0) return 0;
        if (tau < 0.14) return EaseInOut(tau / 0.14);
        if (tau < 0.30) return Lerp(1.0, -0.25, EaseInOut((tau - 0.14) / 0.16));
        return tau < 0.50 ? Lerp(-0.25, 0, EaseInOut((tau - 0.30) / 0.20)) : 0;
    }

    /// <summary>Soft ceiling: identity up to 1 (a normal beat's peak), then saturating to at most
    /// 1 + <paramref name="headroom"/>, so summed pulses (post-extrasystolic beats, short AF cycles)
    /// overshoot the set systolic value only a little.</summary>
    public static double SoftCeiling(double x, double headroom) =>
        x <= 1.0 ? x : 1.0 + headroom * Math.Tanh((x - 1.0) / headroom);

    private static double EaseOut(double u) => Math.Sin(0.5 * Math.PI * u);

    /// <summary>0 → 1, steep, from a slightly rounded foot.</summary>
    private static double Upstroke(double u) => Math.Pow(Math.Sin(0.5 * Math.PI * u), 1.3);

    /// <summary>1 → 0 with smooth ends and the steepest part early (diastolic run-off).</summary>
    private static double RunOff(double u) => 1 - EaseInOut(Math.Pow(u, 0.7));

    private static double EaseInOut(double u) => 0.5 - 0.5 * Math.Cos(Math.PI * u);

    private static double Lerp(double a, double b, double u) => a + (b - a) * u;
}
