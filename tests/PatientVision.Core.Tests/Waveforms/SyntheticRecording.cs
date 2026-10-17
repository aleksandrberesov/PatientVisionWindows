namespace PatientVision.Core.Tests.Waveforms;

/// <summary>Builds a CardioSimulator-style recording (raw ADC, baseline 1024, 1024 counts/mV) with a
/// known rate, to test resampling, lead derivation and R-peak detection.</summary>
internal static class SyntheticRecording
{
    /// <summary>Lead I and either II or III, plus V2 and V6; beats at <paramref name="bpm"/>.</summary>
    public static Dictionary<string, int[]> Leads(int sampleRate, double bpm, double seconds, bool withLeadII)
    {
        var n = (int)Math.Round(seconds * sampleRate);
        var rr = 60.0 / bpm;
        var leadI = new int[n];
        var leadII = new int[n];
        var leadIII = new int[n];
        var v2 = new int[n];
        var v6 = new int[n];
        for (var i = 0; i < n; i++)
        {
            var t = i / (double)sampleRate;
            var phase = (t - 0.3) % rr;
            if (phase < 0) phase += rr;
            var since = phase > rr / 2 ? phase - rr : phase;
            var qrs = Math.Exp(-0.5 * Math.Pow(since / 0.012, 2));
            var tw = Math.Exp(-0.5 * Math.Pow((since - 0.28) / 0.05, 2));
            var mvI = 0.6 * qrs + 0.15 * tw;
            var mvII = 1.1 * qrs + 0.25 * tw;
            leadI[i] = Adc(mvI);
            leadII[i] = Adc(mvII);
            leadIII[i] = Adc(mvII - mvI);
            v2[i] = Adc(-0.8 * qrs + 0.3 * tw);
            v6[i] = Adc(0.9 * qrs + 0.2 * tw);
        }

        var leads = new Dictionary<string, int[]> { ["I"] = leadI, ["V2"] = v2, ["V6"] = v6 };
        if (withLeadII) leads["II"] = leadII;
        else leads["III"] = leadIII;
        return leads;
    }

    /// <summary>Exact value of a sine test lead at time t (mV), for resampling checks.</summary>
    public static double Sine(double t, double hz) => 0.5 * Math.Sin(2 * Math.PI * hz * t);

    public static int[] SineAdc(int sampleRate, double hz, double seconds)
    {
        var n = (int)Math.Round(seconds * sampleRate);
        var x = new int[n];
        for (var i = 0; i < n; i++) x[i] = Adc(Sine(i / (double)sampleRate, hz));
        return x;
    }

    private static int Adc(double mv) => (int)Math.Round(1024 + 1024 * mv);
}
