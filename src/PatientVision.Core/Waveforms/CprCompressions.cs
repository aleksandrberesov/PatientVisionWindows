namespace PatientVision.Core.Waveforms;

/// <summary>
/// Chest compressions while CPR is active: a metronome at the CPR rate whose compressions add a
/// large artefact to the ECG (as a heart-vector term, so the leads stay consistent) and drive
/// pressure pulses on pleth / ABP / PAP / CVP.
/// </summary>
internal sealed class CprCompressions
{
    private static readonly Vec3 ArtefactVector = new(0.25, 1.4, 0.7);

    /// <summary>Longest compression effect (ECG artefact) after the compression starts (s).</summary>
    private const double Effect = 0.6;

    private readonly double[] _times = new double[8];
    private PhaseOscillator _metronome = new(0.9);
    private int _next;
    private double _last = double.NegativeInfinity;

    public void Reset()
    {
        Array.Fill(_times, double.NegativeInfinity);
        _metronome = new PhaseOscillator(0.9);
        _next = 0;
        _last = double.NegativeInfinity;
    }

    /// <summary>Run the metronome over (t0, t0 + dt].</summary>
    public void Step(double t0, double dt, bool active, double ratePerMin)
    {
        if (!active)
        {
            _metronome.Phase = 0.9;
            return;
        }
        if (_metronome.Step(dt, ratePerMin, out var off))
        {
            _last = t0 + off;
            _times[_next] = _last;
            _next = (_next + 1) % _times.Length;
            _metronome.Continue(1.0, dt - off, ratePerMin);
        }
    }

    /// <summary>Summed normalised compression pressure at <paramref name="t"/> (0..~1).</summary>
    public double Pressure(double t, double delay)
    {
        if (t - _last > Effect + delay) return 0;
        var sum = 0.0;
        foreach (var c in _times) sum += PulseKernels.Compression(t - c - delay);
        return sum;
    }

    /// <summary>Add the compression artefact to the heart vector.</summary>
    public void AddArtefact(double t, ref Vec3 h)
    {
        if (t - _last > Effect) return;
        var sum = 0.0;
        foreach (var c in _times) sum += PulseKernels.CompressionArtefact(t - c);
        if (sum != 0) h.Add(ArtefactVector, sum);
    }
}
