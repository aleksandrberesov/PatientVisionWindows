namespace PatientVision.Core.Waveforms;

/// <summary>
/// SplitMix64 pseudo-random generator. Used instead of <see cref="System.Random"/> because its
/// algorithm is fixed and trivially portable, so the Android port can reproduce the same streams
/// (Kotlin: identical ULong arithmetic).
/// </summary>
internal sealed class WaveRandom
{
    private ulong _state;

    public WaveRandom(ulong seed) => _state = seed;

    public ulong NextUInt64()
    {
        var z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Uniform in [0, 1).</summary>
    public double NextDouble() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));

    public double Range(double lo, double hi) => lo + (hi - lo) * NextDouble();

    /// <summary>Zero mean, unit variance, uniform in ±√3: a cheap stand-in for a normal draw where only
    /// the variance matters (noise and random walks that are filtered anyway).</summary>
    public double NextNoise() => (2.0 * NextDouble() - 1.0) * 1.7320508075688772;

    /// <summary>Standard normal (Box-Muller, no cached second value so the stream stays simple).</summary>
    public double NextGaussian()
    {
        var u1 = 1.0 - NextDouble();
        var u2 = NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
