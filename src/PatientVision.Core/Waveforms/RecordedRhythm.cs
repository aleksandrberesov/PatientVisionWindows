namespace PatientVision.Core.Waveforms;

/// <summary>
/// A recorded rhythm (CardioSimulator <c>rhythm</c> message: raw ADC, baseline 1024, 1024 counts/mV)
/// prepared for looped playback at the engine rate. All 12 leads share ONE loop length (the shortest
/// lead received), missing limb leads are derived with Einthoven / Goldberger, missing precordials by
/// CardioSimulator's V2/V6 angular projection (or copied from the nearest available lead), and R peaks
/// are detected once on lead II for the QRS tone, the measured heart rate and the pulse waves.
/// </summary>
internal sealed class RecordedRhythm
{
    public const int AdcBaseline = 1024;
    public const double AdcCountsPerMv = 1024.0;

    private RecordedRhythm(float[][] leads, int[] peaks, double? heartRate)
    {
        Leads = leads;
        Length = leads[0].Length;
        IsPeak = new bool[Length];
        foreach (var p in peaks) IsPeak[p] = true;
        HeartRate = heartRate;
    }

    /// <summary>Loop length in engine samples.</summary>
    public int Length { get; }

    /// <summary>[12][Length] in <see cref="WaveChannels.EcgLeads"/> order, mV.</summary>
    public float[][] Leads { get; }

    /// <summary>True at the R-peak samples of the loop (none when no organised beats were found).</summary>
    public bool[] IsPeak { get; }

    /// <summary>Heart rate from the detected R peaks, or null (no beats, or an implausible rate).</summary>
    public double? HeartRate { get; }

    public static RecordedRhythm Create(int sourceRate, IReadOnlyDictionary<string, int[]> leadsAdc, int engineRate)
    {
        if (sourceRate <= 0) sourceRate = 500;
        var source = new double[12][];
        var length = int.MaxValue;
        foreach (var (token, samples) in leadsAdc)
        {
            if (samples is not { Length: > 1 } || WaveChannels.FromLeadToken(token) is not { } channel) continue;
            var lead = (int)channel;
            source[lead] = new double[samples.Length];
            for (var i = 0; i < samples.Length; i++) source[lead][i] = (samples[i] - AdcBaseline) / AdcCountsPerMv;
            length = Math.Min(length, samples.Length);
        }
        if (length == int.MaxValue) throw new ArgumentException("The rhythm contains no ECG lead.", nameof(leadsAdc));
        for (var k = 0; k < 12; k++)
            if (source[k] is { } s && s.Length != length) source[k] = s[..length];

        DeriveLimbLeads(source, length);
        DerivePrecordialLeads(source);

        var outLength = Math.Max(2, (int)Math.Round(length * (double)engineRate / sourceRate));
        var leads = new float[12][];
        for (var k = 0; k < 12; k++) leads[k] = Resample(source[k], outLength, sourceRate / (double)engineRate);

        var peaks = RPeakDetector.Detect(leads[1], engineRate);
        var heartRate = MeasureRate(ref peaks, outLength, engineRate);
        return new RecordedRhythm(leads, peaks, heartRate);
    }

    private static void DeriveLimbLeads(double[][] s, int n)
    {
        const int I = 0, II = 1, III = 2, AVR = 3, AVL = 4, AVF = 5;
        if (s[I] == null && s[II] != null && s[III] != null) s[I] = Combine(n, k => s[II][k] - s[III][k]);
        if (s[II] == null && s[I] != null && s[III] != null) s[II] = Combine(n, k => s[I][k] + s[III][k]);
        if (s[I] != null && s[II] != null)
        {
            s[III] ??= Combine(n, k => s[II][k] - s[I][k]);
            s[AVR] ??= Combine(n, k => -(s[I][k] + s[II][k]) / 2);
            s[AVL] ??= Combine(n, k => s[I][k] - s[II][k] / 2);
            s[AVF] ??= Combine(n, k => s[II][k] - s[I][k] / 2);
        }

        // Not derivable (fewer than two independent limb leads): fall back to the reference lead.
        var reference = s[II] ?? s[I] ?? s[III] ?? Array.Find(s, x => x != null)!;
        for (var k = I; k <= AVF; k++) s[k] ??= reference;
    }

    private static void DerivePrecordialLeads(double[][] s)
    {
        const int V1 = 6, V2 = 7, V6 = 11;
        if (s[V2] != null && s[V6] != null)
        {
            var n = Math.Min(s[V2].Length, s[V6].Length);
            double[] angles = { 115, 94, 70, 45, 23, 0 };
            var v2a = 94.0 * Math.PI / 180.0;
            var det = -Math.Sin(v2a);
            for (var k = V1; k <= V6; k++)
            {
                if (s[k] != null) continue;
                var a = angles[k - V1] * Math.PI / 180.0;
                var alpha = -Math.Sin(a) / det;
                var beta = (Math.Cos(v2a) * Math.Sin(a) - Math.Cos(a) * Math.Sin(v2a)) / det;
                s[k] = Combine(n, i => alpha * s[V2][i] + beta * s[V6][i]);
            }
        }

        for (var k = V1; k <= V6; k++)
        {
            if (s[k] != null) continue;
            for (var d = 1; d <= 5 && s[k] == null; d++)
            {
                if (k - d >= V1 && s[k - d] != null) s[k] = s[k - d];
                else if (k + d <= V6 && s[k + d] != null) s[k] = s[k + d];
            }
            s[k] ??= s[1];
        }
    }

    private static double[] Combine(int n, Func<int, double> f)
    {
        var r = new double[n];
        for (var i = 0; i < n; i++) r[i] = f(i);
        return r;
    }

    /// <summary>Circular linear interpolation onto <paramref name="outLength"/> samples covering exactly
    /// one loop; a box pre-filter limits aliasing when decimating.</summary>
    private static float[] Resample(double[] src, int outLength, double ratio)
    {
        var n = src.Length;
        var x = src;
        var box = (int)Math.Round(ratio);
        if (box >= 2)
        {
            x = new double[n];
            for (var i = 0; i < n; i++)
            {
                double sum = 0;
                for (var j = 0; j < box; j++) sum += src[((i + j - box / 2) % n + n) % n];
                x[i] = sum / box;
            }
        }

        var result = new float[outLength];
        for (var i = 0; i < outLength; i++)
        {
            var pos = i * (double)n / outLength;
            var i0 = (int)pos;
            var frac = pos - i0;
            var a = x[i0 % n];
            var b = x[(i0 + 1) % n];
            result[i] = (float)(a + (b - a) * frac);
        }
        return result;
    }

    /// <summary>
    /// Heart rate from the inner R-R intervals (the seam interval depends on where the recording was
    /// cut, so it is left out). A seam interval much shorter than the others would double-trigger the
    /// QRS tone at every loop, so its last peak is dropped. Implausible rates (any R-R under 180 ms or a
    /// rate outside 20..300/min, e.g. VF) yield null and no beats.
    /// </summary>
    private static double? MeasureRate(ref int[] peaks, int length, int sampleRate)
    {
        if (peaks.Length == 0) return null;
        var loopSeconds = length / (double)sampleRate;
        if (peaks.Length < 3)
        {
            var hr = 60.0 * peaks.Length / loopSeconds;
            if (hr is >= 20 and <= 300) return hr;
            peaks = Array.Empty<int>();
            return null;
        }

        double sum = 0, min = double.MaxValue;
        for (var i = 1; i < peaks.Length; i++)
        {
            var rr = (peaks[i] - peaks[i - 1]) / (double)sampleRate;
            sum += rr;
            min = Math.Min(min, rr);
        }
        var mean = sum / (peaks.Length - 1);
        var rate = 60.0 / mean;
        if (min < 0.18 || rate is < 20 or > 300)
        {
            peaks = Array.Empty<int>();
            return null;
        }

        var seam = (length - peaks[^1] + peaks[0]) / (double)sampleRate;
        if (seam < 0.6 * mean) peaks = peaks[..^1];
        return rate;
    }
}
