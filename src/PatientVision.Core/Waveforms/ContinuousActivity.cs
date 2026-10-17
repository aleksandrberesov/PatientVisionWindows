namespace PatientVision.Core.Waveforms;

/// <summary>
/// Chaotic electrical activity as a small bank of oscillators whose frequencies and amplitudes wander
/// (Ornstein-Uhlenbeck) inside a band, each along its own fixed heart-vector direction. Used for
/// atrial fibrillation f-waves (5-7.5 Hz, ~0.1 mV) and ventricular fibrillation (4-8 Hz).
/// </summary>
internal sealed class FibrillationBank
{
    private readonly Vec3[] _directions;
    private readonly double _fLow;
    private readonly double _fHigh;
    private readonly double _freqDiffusion;
    private readonly double[] _phase;
    private readonly double[] _freq;
    private readonly double[] _meanFreq;
    private readonly double[] _amp;

    public FibrillationBank(Vec3[] directions, double fLow, double fHigh, double freqDiffusion)
    {
        _directions = directions;
        _fLow = fLow;
        _fHigh = fHigh;
        _freqDiffusion = freqDiffusion;
        _phase = new double[directions.Length];
        _freq = new double[directions.Length];
        _meanFreq = new double[directions.Length];
        _amp = new double[directions.Length];
    }

    public void Reset(WaveRandom rng)
    {
        for (var k = 0; k < _phase.Length; k++)
        {
            _phase[k] = rng.Range(0, 2 * Math.PI);
            _meanFreq[k] = _fLow + (_fHigh - _fLow) * (k + 0.5) / _phase.Length;
            _freq[k] = _meanFreq[k];
            _amp[k] = rng.Range(0.7, 1.1);
        }
    }

    public void Step(double dt, WaveRandom rng)
    {
        var sq = Math.Sqrt(dt);
        for (var k = 0; k < _phase.Length; k++)
        {
            var f = _freq[k] + 1.5 * (_meanFreq[k] - _freq[k]) * dt + _freqDiffusion * sq * rng.NextNoise();
            _freq[k] = Math.Clamp(f, _fLow, _fHigh);
            var a = _amp[k] + 0.8 * (1.0 - _amp[k]) * dt + 0.55 * sq * rng.NextNoise();
            _amp[k] = Math.Clamp(a, 0.25, 1.7);
            _phase[k] += 2 * Math.PI * _freq[k] * dt;
            if (_phase[k] > 2 * Math.PI) _phase[k] -= 2 * Math.PI;
        }
    }

    public void Add(double gain, ref Vec3 h)
    {
        for (var k = 0; k < _phase.Length; k++)
            h.Add(_directions[k], gain * _amp[k] * Math.Sin(_phase[k]));
    }
}

/// <summary>
/// Torsades de pointes, after CardioSimulator's SyntheticEcg: a heart vector pulsing at the ventricular
/// rate (|sin(πφ)|^2.2) whose frontal direction rotates once per 2.8 s, so every lead shows the
/// waxing / waning "twisting of the points" with its own timing.
/// </summary>
internal sealed class TorsadesGenerator
{
    private const double TwistPeriod = 2.8;
    private const double PeakMv = 1.2;

    private double _beatPhase;
    private double _elapsed;

    public void Reset()
    {
        _beatPhase = 0.2;
        _elapsed = 0;
    }

    /// <summary>Advance; returns true when a complex peaks inside the step (offset from step start).</summary>
    public bool Step(double dt, double ratePerMin, out double peakOffset)
    {
        peakOffset = 0;
        var rate = ratePerMin / 60.0 * (1.0 + 0.08 * Math.Sin(2 * Math.PI * 0.11 * _elapsed));
        var before = _beatPhase;
        _beatPhase += rate * dt;
        _elapsed += dt;
        var peaked = before < 0.5 && _beatPhase >= 0.5;
        if (peaked) peakOffset = (0.5 - before) / rate;
        if (_beatPhase >= 1.0) _beatPhase -= 1.0;
        return peaked;
    }

    public void Add(double gain, ref Vec3 h)
    {
        var mag = Math.Pow(Math.Abs(Math.Sin(Math.PI * _beatPhase)), 2.2) * PeakMv * gain;
        var theta = 2 * Math.PI * _elapsed / TwistPeriod;
        h.Add(new Vec3(Math.Cos(theta), Math.Sin(theta), 0.45 * Math.Sin(theta + 1.0)), mag);
    }
}

/// <summary>Typical (counter-clockwise) flutter F wave: slow descent then a quicker rise, negative
/// sawtooth in II / III / aVF, small in I.</summary>
internal static class FlutterWave
{
    private static readonly Vec3 Direction = new(0.03, 0.34, 0.10);

    public static void Add(double phase, double gain, ref Vec3 h)
    {
        const double fall = 0.8;
        double s;
        if (phase < fall)
        {
            var u = phase / fall;
            s = 0.5 - u + 0.08 * Math.Sin(Math.PI * u);
        }
        else
        {
            var u = (phase - fall) / (1 - fall);
            s = -0.5 + u * u * (3 - 2 * u);
        }
        h.Add(Direction, gain * s);
    }
}
