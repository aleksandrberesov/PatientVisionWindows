namespace PatientVision.Core.Network;

/// <summary>
/// A recorded rhythm received over TCP (CardioSimulator <c>rhythm</c>): raw ADC samples per lead, looped by the
/// waveform engine. Samples are baseline-centred on <see cref="BaselineAdc"/> at <see cref="AdcCountsPerMv"/>
/// counts per mV, so mV = (s − 1024) / 1024. Usually 12 leads, sometimes only the independent ones; the engine
/// derives a missing limb lead (III = II − I, aVR = −(I+II)/2, aVL = I − II/2, aVF = II − I/2).
/// </summary>
public sealed record RecordedRhythm(
    string Pathology,
    string Hash,
    string? Revision,
    int SampleRate,
    IReadOnlyDictionary<EcgLead, int[]> Leads)
{
    public const int BaselineAdc = 1024;
    public const double AdcCountsPerMv = 1024.0;
    public const int DefaultSampleRate = 500;

    /// <summary>Accepted sample-rate range; anything else is treated as the 500 Hz default.</summary>
    public const int MinSampleRate = 50;
    public const int MaxSampleRate = 10_000;

    /// <summary>Converts one raw sample to millivolts.</summary>
    public static double ToMillivolts(int sample) => (sample - BaselineAdc) / AdcCountsPerMv;

    /// <summary>Length of the longest lead, in samples.</summary>
    public int SampleCount
    {
        get
        {
            var n = 0;
            foreach (var samples in Leads.Values) n = Math.Max(n, samples.Length);
            return n;
        }
    }

    public double DurationSeconds => SampleRate > 0 ? SampleCount / (double)SampleRate : 0;
}
