namespace PatientVision.Core.Waveforms;

/// <summary>
/// R-peak detection on one looped lead (the loop wraps, so a QRS split by the seam is found once).
/// Slope-energy detector: 0.6 s moving-average baseline removal, squared central difference,
/// 80 ms integration, threshold at 30 % of the 99th percentile, 250 ms refractory; the peak is the
/// extreme of the dominant polarity inside each detection region.
/// </summary>
internal static class RPeakDetector
{
    public static int[] Detect(float[] x, int sampleRate)
    {
        var n = x.Length;
        if (n < sampleRate / 2) return Array.Empty<int>();

        var hp = new double[n];
        var baseline = CircularMean(x, (int)(0.6 * sampleRate));
        for (var i = 0; i < n; i++) hp[i] = x[i] - baseline[i];

        var energy = new float[n];
        for (var i = 0; i < n; i++)
        {
            var d = hp[(i + 1) % n] - hp[(i - 1 + n) % n];
            energy[i] = (float)(d * d);
        }
        var integrated = CircularMean(energy, Math.Max(1, (int)(0.08 * sampleRate)));

        var sorted = (double[])integrated.Clone();
        Array.Sort(sorted);
        var threshold = 0.3 * sorted[(int)(0.99 * (n - 1))];
        if (!(threshold > 1e-12)) return Array.Empty<int>();

        // Start scanning where the energy is below threshold so a region never straddles the seam.
        var start = 0;
        while (start < n && integrated[start] >= threshold) start++;
        if (start == n) return Array.Empty<int>();

        var regions = new List<(int From, int To)>();
        var inRegion = false;
        var from = 0;
        for (var k = 1; k <= n; k++)
        {
            var i = (start + k) % n;
            var above = integrated[i] >= threshold;
            if (above && !inRegion)
            {
                inRegion = true;
                from = start + k;
            }
            else if (!above && inRegion)
            {
                inRegion = false;
                regions.Add((from, start + k - 1));
            }
        }

        // Dominant polarity: compare the summed positive and negative extremes over all regions.
        double pos = 0, neg = 0;
        foreach (var (f, t) in regions)
        {
            double max = 0, min = 0;
            for (var k = f; k <= t; k++)
            {
                var v = hp[k % n];
                if (v > max) max = v;
                if (v < min) min = v;
            }
            pos += max;
            neg -= min;
        }
        var sign = pos >= neg ? 1.0 : -1.0;

        var refractory = (int)(0.25 * sampleRate);
        var widen = (int)(0.04 * sampleRate);
        var peaks = new List<int>();
        foreach (var (f, t) in regions)
        {
            var best = f;
            var bestValue = double.NegativeInfinity;
            for (var k = f - widen; k <= t + widen; k++)
            {
                var v = sign * hp[((k % n) + n) % n];
                if (v > bestValue)
                {
                    bestValue = v;
                    best = k;
                }
            }
            var idx = ((best % n) + n) % n;
            if (peaks.Count > 0 && Distance(peaks[^1], idx, n) < refractory)
            {
                if (sign * hp[idx] > sign * hp[peaks[^1]]) peaks[^1] = idx;
                continue;
            }
            peaks.Add(idx);
        }
        if (peaks.Count > 1 && Distance(peaks[^1], peaks[0], n) < refractory) peaks.RemoveAt(peaks.Count - 1);

        peaks.Sort();
        return peaks.ToArray();
    }

    private static int Distance(int a, int b, int n)
    {
        var d = Math.Abs(a - b) % n;
        return Math.Min(d, n - d);
    }

    private static double[] CircularMean(float[] x, int window)
    {
        var n = x.Length;
        window = Math.Clamp(window, 1, n);
        var half = window / 2;
        var result = new double[n];
        double sum = 0;
        for (var k = -half; k < window - half; k++) sum += x[((k % n) + n) % n];
        for (var i = 0; i < n; i++)
        {
            result[i] = sum / window;
            sum += x[(i + window - half) % n] - x[((i - half) % n + n) % n];
        }
        return result;
    }
}
