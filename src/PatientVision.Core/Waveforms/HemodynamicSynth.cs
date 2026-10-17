namespace PatientVision.Core.Waveforms;

/// <summary>Per-advance snapshot of the state fields that scale the pressure / pleth channels.</summary>
internal readonly record struct HemodynamicInputs(
    double AbpSystolic, double AbpDiastolic, double PapSystolic, double PapDiastolic, double Cvp, double PerfusionIndex);

/// <summary>
/// Pleth, ABP, PAP and CVP from the scheduled beats. Each ejecting beat adds a pulse (scaled by its
/// stroke factor) after a transit delay; positive-pressure inspiration adds a small respiratory swing.
/// A perfusion level falls to 0 within a few seconds when no beat has ejected (VF, asystole,
/// torsades, a recording without beats), so ABP decays towards <see cref="ArrestPressure"/> and pleth
/// goes flat; chest compressions then drive their own pulses.
/// </summary>
internal sealed class HemodynamicSynth
{
    /// <summary>Pressure the arterial line settles at in circulatory arrest (mmHg).</summary>
    public const double ArrestPressure = 12;

    /// <summary>Duration of the CVP a wave from the P onset (raised cosine peaking at
    /// <see cref="CardiacScheduler.AtrialKick"/>).</summary>
    private const double AWaveWidth = 2 * CardiacScheduler.AtrialKick;

    /// <summary>Longest time a beat still shapes the pressures: the pleth run-off of the slowest
    /// rate (10/min, 6 s) plus the v wave.</summary>
    private const double MaxBeatEffect = 7.0;

    private readonly WaveRandom _rng;
    private double _perfusion = 1;
    private double _noise;

    public HemodynamicSynth(WaveRandom rng) => _rng = rng;

    public void Compute(double t, double dt, CardiacScheduler heart, CprCompressions cpr, double pawNorm,
        in HemodynamicInputs inp, out double pleth, out double abp, out double pap, out double cvp)
    {
        double plethSum = 0, abpSum = 0, papSum = 0, cvpWaves = 0, period = 1.0, latest = double.NegativeInfinity;
        var beats = heart.Beats;
        for (var age = 0; age < beats.Capacity; age++)
        {
            ref var b = ref beats.Back(age);
            if (!b.Used) break;
            var since = t - b.R;
            if (since > MaxBeatEffect) break;
            // Nothing of a beat is left once its pleth run-off (one period) and v wave are over.
            if (b.Cancelled || since < -0.2 || since > b.Period + 1.0) continue;
            if (since >= 0 && b.R > latest)
            {
                latest = b.R;
                period = b.Period;
            }
            var s = b.PulseScale;
            if (b.Stroke > 0)
            {
                plethSum += b.Stroke * PulseKernels.Pleth(since - PulseKernels.PlethDelay, s, b.Period);
                abpSum += b.Stroke * PulseKernels.Arterial(since - PulseKernels.ArterialDelay, s);
                papSum += b.Stroke * PulseKernels.Pulmonary(since - PulseKernels.PulmonaryDelay, s);
            }
            // c wave (tricuspid bulging: a shoulder on the a-wave descent) and v wave (atrial filling
            // during systole, with the slower y descent after it).
            cvpWaves += 2.6 * Gauss(since - 0.12, 0.045, 0.045) + 5.4 * Gauss(since - 0.50 * s, 0.10, 0.16);
        }

        var atria = heart.Atria;
        for (var age = 0; age < atria.Capacity; age++)
        {
            ref var a = ref atria.Back(age);
            if (!a.Used) break;
            var since = t - a.Onset;
            if (since > AWaveWidth) break;
            if (a.Cancelled || since < 0) continue;
            cvpWaves += (a.Cannon ? 1.5 : 1.0) * 6.6 * (0.5 - 0.5 * Math.Cos(2 * Math.PI * since / AWaveWidth));
        }

        var target = t - heart.LastPerfusingR < Math.Max(2.5, 1.6 * period) ? 1.0 : 0.0;
        var tau = target > _perfusion ? 1.5 : 1.8;
        _perfusion += (target - _perfusion) * Math.Min(1.0, dt / tau);
        _noise += (0.012 * _rng.NextNoise() - _noise) * 0.05;

        var resp = pawNorm - 0.4;
        var cprPressure = cpr.Pressure(t, PulseKernels.ArterialDelay * 0.5);

        var plethGain = inp.PerfusionIndex > 0 ? Math.Clamp(1.0 + 0.4 * Math.Log(inp.PerfusionIndex), 0.05, 1.5) : 0.05;
        pleth = plethGain * (PulseKernels.SoftCeiling(plethSum * (1.0 + 0.04 * resp), 0.12) + 0.35 * cprPressure) + _noise;

        var abpFloor = Math.Min(ArrestPressure, inp.AbpDiastolic);
        abp = abpFloor + _perfusion * (inp.AbpDiastolic - abpFloor)
            + (inp.AbpSystolic - inp.AbpDiastolic) * PulseKernels.SoftCeiling(abpSum, 0.08)
            + 1.5 * resp + 55.0 * cprPressure;

        var papFloor = Math.Min(8.0, inp.PapDiastolic);
        pap = papFloor + _perfusion * (inp.PapDiastolic - papFloor)
            + (inp.PapSystolic - inp.PapDiastolic) * PulseKernels.SoftCeiling(papSum, 0.08)
            + 2.0 * resp + 18.0 * cprPressure;

        cvp = inp.Cvp - 3.3 * _perfusion + cvpWaves + 1.4 * resp + 9.0 * cprPressure;
    }

    private static double Gauss(double x, double sigmaBefore, double sigmaAfter)
    {
        var z = x / (x < 0 ? sigmaBefore : sigmaAfter);
        return z is < -4.0 or > 4.0 ? 0 : Math.Exp(-0.5 * z * z);
    }
}
