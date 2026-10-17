using PatientVision.Core.Domain;

namespace PatientVision.Core.Waveforms;

/// <summary>Per-advance snapshot of the state fields that drive the respiratory channels.
/// <see cref="Rate"/> is breaths/min (0 = apnea).</summary>
internal readonly record struct RespiratoryInputs(
    double Rate, double Pip, double Peep, double TidalVolumeMl, double EtCo2, double ImCo2, CapnoShape Shape);

/// <summary>
/// Breath cycle (phase accumulator, I:E 1:2) and the waves it drives, shaped after concept rows 7-9:
/// Paw (volume control: straight ramp to a sharp PIP, straight release, flat PEEP), Flow (square
/// inspiratory plateau = Vt / Ti, sharp expiratory spike with a two-exponential return), CO2 (flat
/// inspired baseline, steep upstroke with a rounded shoulder, rising alveolar plateau to EtCO2, steep
/// inspiratory downstroke; shark-fin and irregular variants) and a normalised impedance Resp wave.
/// At rate 0 every channel relaxes to its baseline (apnea); breathing resumes at a breath start.
/// </summary>
internal sealed class RespiratorySynth
{
    private const double InspFraction = 1.0 / 3.0;
    private const double ReleaseFraction = 0.30;
    private const double UpstrokeStart = 0.46;

    private readonly WaveRandom _rng;
    private PhaseOscillator _osc = new(0.55);
    private bool _apnea;
    private bool _fresh = true;
    private double _breathSeconds = 3.0;
    private double _co2Start;
    private double _co2Scale = 1.0;
    private double _cleftAt = -1;

    public RespiratorySynth(WaveRandom rng) => _rng = rng;

    /// <summary>Breath phase, 0 = start of inspiration.</summary>
    public double Phase => _osc.Phase;

    /// <summary>0 at the Paw baseline .. 1 at PIP (drives the respiratory swing of the pressures).</summary>
    public double PawNorm { get; private set; }

    public double Paw { get; private set; }

    public double Flow { get; private set; }

    public double Co2 { get; private set; }

    public double Resp { get; private set; }

    public void Step(double dt, in RespiratoryInputs inp)
    {
        var baseline = PawBaseline(inp.Pip, inp.Peep);
        if (!(inp.Rate > 0))
        {
            Relax(dt, inp, baseline);
            return;
        }

        if (_fresh || _apnea)
        {
            // First breath (mid-cycle) or breathing resumes after apnea (at a breath start).
            if (_apnea) _osc = new PhaseOscillator(0);
            _fresh = _apnea = false;
            StartBreath(inp);
            _osc.Multiplier = _breathSeconds * inp.Rate / 60.0;
        }
        else if (_osc.Step(dt, inp.Rate, out var off))
        {
            StartBreath(inp);
            _osc.Continue(_breathSeconds * inp.Rate / 60.0, dt - off, inp.Rate);
        }

        var phi = _osc.Phase;
        Paw = PawAt(phi, inp.Pip, baseline);
        PawNorm = inp.Pip > baseline ? (Paw - baseline) / (inp.Pip - baseline) : 0;
        Flow = FlowAt(phi, inp.TidalVolumeMl);
        Co2 = Co2At(phi, inp);
        var r = phi < InspFraction
            ? 0.5 * (1 - Math.Cos(Math.PI * phi / InspFraction))
            : 0.5 * (1 + Math.Cos(Math.PI * (phi - InspFraction) / (1 - InspFraction)));
        Resp = 0.1 + 0.8 * r;
    }

    /// <summary>Paw baseline: PEEP, or 0.3·PIP when PEEP is within 4 cmH2O of PIP (the concept's
    /// 20/20/20 defaults) so the wave keeps the concept's visible swing.</summary>
    public static double PawBaseline(double pip, double peep) => peep >= pip - 4 ? 0.3 * pip : peep;

    private void StartBreath(in RespiratoryInputs inp)
    {
        _co2Start = Co2;
        var m = 1.0;
        _co2Scale = 1.0;
        _cleftAt = -1;
        if (inp.Shape == CapnoShape.Irregular)
        {
            m = Math.Clamp(Math.Exp(0.18 * _rng.NextGaussian()), 0.6, 1.6);
            _co2Scale = _rng.Range(0.72, 1.0);
            if (_rng.NextDouble() < 0.35) _cleftAt = _rng.Range(0.62, 0.9);
        }
        _breathSeconds = 60.0 / inp.Rate * m;
    }

    private static double PawAt(double phi, double pip, double baseline)
    {
        if (phi < InspFraction) return baseline + (pip - baseline) * phi / InspFraction;
        if (phi < InspFraction + ReleaseFraction) return pip - (pip - baseline) * (phi - InspFraction) / ReleaseFraction;
        return baseline;
    }

    private double FlowAt(double phi, double tidalVolumeMl)
    {
        var ti = InspFraction * _breathSeconds;
        var inspFlow = tidalVolumeMl / 1000.0 / ti * 60.0;
        if (phi < InspFraction)
        {
            var tau = phi * _breathSeconds;
            return inspFlow * Smooth(tau / 0.06) * Smooth((ti - tau) / 0.04);
        }

        var te = (phi - InspFraction) * _breathSeconds;
        return -2.0 * inspFlow * Smooth(te / 0.05) * (0.45 * Math.Exp(-te / 0.12) + 0.55 * Math.Exp(-te / 0.55));
    }

    private double Co2At(double phi, in RespiratoryInputs inp)
    {
        var im = inp.ImCo2;
        var end = im + (inp.EtCo2 - im) * _co2Scale;
        var down = Math.Min(0.15 / _breathSeconds, 0.08);
        if (phi < down) return _co2Start + (im - _co2Start) * EaseInOut(phi / down);

        double value;
        if (inp.Shape == CapnoShape.SharkFin)
        {
            const double start = 0.36, k = 0.2;
            value = phi < start ? im
                : im + (end - im) * (1 - Math.Exp(-(phi - start) / k)) / (1 - Math.Exp(-(1 - start) / k));
        }
        else
        {
            var up = Math.Min(0.18 / _breathSeconds, 0.1);
            var shoulder = im + 0.88 * (end - im);
            if (phi < UpstrokeStart) value = im;
            else if (phi < UpstrokeStart + up)
            {
                var u = 1 - (phi - UpstrokeStart) / up;
                value = im + (shoulder - im) * (1 - u * u * u);
            }
            else
            {
                // Alveolar plateau: a rounded shoulder, then a gentle linear rise to EtCO2.
                var v = (phi - UpstrokeStart - up) / (1 - UpstrokeStart - up);
                var w = 1 - v;
                value = shoulder + (end - shoulder) * (0.45 * (1 - w * w * w * w * w * w) + 0.55 * v);
            }
        }

        if (_cleftAt > 0)
        {
            var z = (phi - _cleftAt) / 0.02;
            if (z is > -4 and < 4) value -= 0.3 * (end - im) * Math.Exp(-0.5 * z * z);
        }
        return value;
    }

    private void Relax(double dt, in RespiratoryInputs inp, double baseline)
    {
        _apnea = true;
        Paw += (baseline - Paw) * Math.Min(1, dt / 0.3);
        PawNorm = 0;
        Flow += (0 - Flow) * Math.Min(1, dt / 0.2);
        Co2 += (inp.ImCo2 - Co2) * Math.Min(1, dt / 0.5);
        Resp += (0.1 - Resp) * Math.Min(1, dt / 0.8);
    }

    private static double Smooth(double u)
    {
        u = Math.Clamp(u, 0, 1);
        return u * u * (3 - 2 * u);
    }

    private static double EaseInOut(double u) => 0.5 - 0.5 * Math.Cos(Math.PI * u);
}
