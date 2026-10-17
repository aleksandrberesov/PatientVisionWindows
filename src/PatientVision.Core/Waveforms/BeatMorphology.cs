namespace PatientVision.Core.Waveforms;

/// <summary>Ventricular activation pattern of one beat.</summary>
internal enum BeatMorph : byte
{
    /// <summary>Narrow supraventricular QRS (sinus, AF, flutter, SVT).</summary>
    Narrow,
    /// <summary>Premature ventricular complex (RV origin, inferior axis, discordant T).</summary>
    Pvc,
    /// <summary>Monomorphic ventricular tachycardia complex (superior axis).</summary>
    Vt,
    /// <summary>Idioventricular escape (complete AV block).</summary>
    Escape,
    /// <summary>RV-paced complex preceded by a pacer spike.</summary>
    Paced,
}

/// <summary>One wave of a beat in the heart-vector model: an asymmetric Gaussian in time carrying a
/// fixed 3-D vector. Repolarisation waves (T) move and widen with the QT scale.</summary>
internal readonly struct EcgWave
{
    public readonly double Offset;
    public readonly double SigmaBefore;
    public readonly double SigmaAfter;
    public readonly Vec3 Vector;
    public readonly bool Repolarisation;

    public EcgWave(double offset, double sigmaBefore, double sigmaAfter, Vec3 vector, bool repolarisation = false)
    {
        Offset = offset;
        SigmaBefore = sigmaBefore;
        SigmaAfter = sigmaAfter;
        Vector = vector;
        Repolarisation = repolarisation;
    }
}

/// <summary>
/// Wave tables of the heart-vector ECG model (seconds relative to the R peak, vectors in mV).
/// Narrow beat at AmplitudeMv 1: R = 1.0 mV in both I and II (frontal axis +30°, as in the concept),
/// S ≈ -0.23 mV, T ≈ +0.24 mV peaking 270 ms after R at 60/min, QRS ≈ 85 ms at any rate.
/// The QRS never scales with the rate; T moves with the Bazett factor sqrt(RR).
/// </summary>
internal static class BeatMorphology
{
    /// <summary>Earliest wave start before R (s): a beat may only be scheduled at least this far ahead.</summary>
    public const double LeadIn = 0.13;

    /// <summary>Latest wave end after R at the slowest rate (s).</summary>
    public const double Tail = 0.85;

    /// <summary>Pacer spike position relative to R (s) and its vector (mV).</summary>
    public const double PacerSpikeOffset = -0.045;

    private static readonly Vec3 PacerSpike = Vec3.Frontal(70, 2.0, 0.5);

    private static readonly EcgWave[] Narrow =
    {
        new(-0.024, 0.0070, 0.0070, Vec3.Frontal(200, 0.12, 0.22)),     // septal q
        new(0.000, 0.0095, 0.0090, Vec3.Frontal(30, 1.1547, -0.40)),    // R
        new(0.026, 0.0085, 0.0095, Vec3.Frontal(225, 0.24, -0.30)),     // terminal S
        new(0.270, 0.0650, 0.0450, Vec3.Frontal(38, 0.26, 0.16), true), // T
    };

    private static readonly EcgWave[] Pvc =
    {
        new(-0.032, 0.020, 0.020, Vec3.Frontal(75, 1.25, -0.55)),
        new(0.030, 0.022, 0.024, Vec3.Frontal(20, 0.85, -0.45)),
        new(0.300, 0.085, 0.065, Vec3.Frontal(250, 0.42, 0.30), true),
    };

    private static readonly EcgWave[] Vt =
    {
        new(-0.030, 0.022, 0.022, Vec3.Frontal(-70, 1.30, -0.50)),
        new(0.035, 0.024, 0.026, Vec3.Frontal(-150, 0.70, 0.40)),
        new(0.260, 0.070, 0.060, Vec3.Frontal(110, 0.45, 0.20), true),
    };

    private static readonly EcgWave[] Escape =
    {
        new(-0.030, 0.020, 0.020, Vec3.Frontal(100, 1.00, -0.30)),
        new(0.035, 0.024, 0.024, Vec3.Frontal(160, 0.50, 0.20)),
        new(0.340, 0.090, 0.070, Vec3.Frontal(-60, 0.35, 0.20), true),
    };

    private static readonly EcgWave[] Paced =
    {
        new(-0.010, 0.024, 0.022, Vec3.Frontal(-75, 1.20, -0.60)),
        new(0.050, 0.026, 0.028, Vec3.Frontal(-160, 0.55, -0.20)),
        new(0.300, 0.090, 0.070, Vec3.Frontal(105, 0.40, 0.30), true),
    };

    /// <summary>Atrial depolarisation relative to the P onset: right then left atrium (≈100 ms,
    /// ≈0.12 mV in II, biphasic in V1).</summary>
    private static readonly EcgWave[] PWave =
    {
        new(0.046, 0.017, 0.017, new Vec3(0.020, 0.085, 0.045)),
        new(0.072, 0.018, 0.018, new Vec3(0.070, 0.030, -0.045)),
    };

    /// <summary>Bazett factor for a preceding RR interval (1 at 60/min).</summary>
    public static double QtScale(double rr) => Math.Sqrt(Math.Clamp(rr, 0.3, 2.0));

    /// <summary>Add one beat's contribution at <paramref name="tRel"/> seconds from its R peak.</summary>
    public static void AddBeat(BeatMorph morph, double tRel, double qtScale, double gain, double halfSample, ref Vec3 h)
    {
        if (morph == BeatMorph.Paced && Math.Abs(tRel - PacerSpikeOffset) <= halfSample
            && tRel - PacerSpikeOffset < halfSample)
            h.Add(PacerSpike, gain);

        var waves = morph switch
        {
            BeatMorph.Pvc => Pvc,
            BeatMorph.Vt => Vt,
            BeatMorph.Escape => Escape,
            BeatMorph.Paced => Paced,
            _ => Narrow,
        };
        AddWaves(waves, tRel, qtScale, gain, ref h);
    }

    /// <summary>Add a P wave at <paramref name="tRel"/> seconds from its onset.</summary>
    public static void AddPWave(double tRel, double gain, ref Vec3 h) => AddWaves(PWave, tRel, 1.0, gain, ref h);

    private static void AddWaves(EcgWave[] waves, double tRel, double qtScale, double gain, ref Vec3 h)
    {
        var widen = 0.6 + 0.4 * qtScale;
        foreach (var w in waves)
        {
            var center = w.Repolarisation ? w.Offset * qtScale : w.Offset;
            var d = tRel - center;
            var sigma = d < 0 ? w.SigmaBefore : w.SigmaAfter;
            if (w.Repolarisation) sigma *= widen;
            var z = d / sigma;
            if (z is < -4.0 or > 4.0) continue;
            h.Add(w.Vector, gain * Math.Exp(-0.5 * z * z));
        }
    }
}
