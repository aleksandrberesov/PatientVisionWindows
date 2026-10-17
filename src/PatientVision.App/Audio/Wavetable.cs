namespace PatientVision.App.Audio;

/// <summary>
/// One period of a band-limited periodic waveform (sum of sine harmonics), normalised to a peak of 1,
/// read with linear interpolation by a phase in [0, 1). Built once; lookups never allocate.
/// </summary>
internal sealed class Wavetable
{
    private const int Size = 4096;

    private readonly float[] _table = new float[Size + 1]; // +1 guard sample for interpolation

    /// <summary>Pure sine: keep-alive tone.</summary>
    public static readonly Wavetable Sine = new(1.0);

    /// <summary>QRS / test tone: a soft sine with a little 2nd and 3rd harmonic so it carries on small
    /// tablet speakers without sounding harsh.</summary>
    public static readonly Wavetable Soft = new(1.0, 0.15, 0.05);

    /// <summary>Alarm pulse timbre per IEC 60601-1-8 6.3.3.1: fundamental plus four harmonics, each within
    /// 15 dB of the fundamental (0.25 = -12 dB), which keeps alarms localisable and audible in a noisy room.
    /// Highest component at the 988 Hz pitch is 4.9 kHz, far below Nyquist at 44.1/48 kHz.</summary>
    public static readonly Wavetable Rich = new(1.0, 0.7, 0.5, 0.35, 0.25);

    private Wavetable(params double[] harmonicAmplitudes)
    {
        var peak = 0.0;
        for (var i = 0; i < Size; i++)
        {
            var x = 2.0 * Math.PI * i / Size;
            var s = 0.0;
            for (var h = 0; h < harmonicAmplitudes.Length; h++) s += harmonicAmplitudes[h] * Math.Sin((h + 1) * x);
            _table[i] = (float)s;
            peak = Math.Max(peak, Math.Abs(s));
        }
        var norm = 1.0 / peak;
        for (var i = 0; i < Size; i++) _table[i] = (float)(_table[i] * norm);
        _table[Size] = _table[0];
    }

    /// <summary>Waveform value at <paramref name="phase"/> (cycles, must be in [0, 1)).</summary>
    public double At(double phase)
    {
        var x = phase * Size;
        var i = (int)x;
        var frac = x - i;
        return _table[i] + (_table[i + 1] - _table[i]) * frac;
    }

    /// <summary>Advances a phase accumulator by <paramref name="increment"/> cycles, wrapping into [0, 1).</summary>
    public static double Advance(double phase, double increment)
    {
        phase += increment;
        return phase >= 1.0 ? phase - Math.Floor(phase) : phase;
    }
}
