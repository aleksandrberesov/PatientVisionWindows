using PatientVision.Core.Domain;
using PatientVision.Core.Waveforms;

namespace PatientVision.Core.Tests.Waveforms;

/// <summary>Helpers to run the engine like the host does (60 fps steps) and read samples back.</summary>
internal static class WaveTestKit
{
    public const double Frame = 1.0 / 60.0;

    /// <summary>Advance in frame-sized steps for <paramref name="seconds"/>.</summary>
    public static void Run(WaveformEngine engine, MonitorState state, double seconds)
    {
        var frames = (int)Math.Round(seconds / Frame);
        for (var i = 0; i < frames; i++) engine.Advance(Frame, state);
    }

    /// <summary>The last <paramref name="seconds"/> of a channel.</summary>
    public static float[] Tail(WaveformEngine engine, WaveChannel channel, double seconds)
    {
        var ring = engine.GetRing(channel);
        var n = (int)Math.Min(ring.Count - ring.Oldest, Math.Round(seconds * engine.SampleRate));
        var result = new float[n];
        for (var i = 0; i < n; i++) result[i] = ring[ring.Count - n + i];
        return result;
    }

    /// <summary>Collect beat events while running.</summary>
    public static List<BeatEvent> RunCollectingBeats(WaveformEngine engine, MonitorState state, double seconds)
    {
        var beats = new List<BeatEvent>();
        void OnBeat(BeatEvent e) => beats.Add(e);
        engine.Beat += OnBeat;
        Run(engine, state, seconds);
        engine.Beat -= OnBeat;
        return beats;
    }

    public static double[] Intervals(IReadOnlyList<BeatEvent> beats)
    {
        var rr = new double[Math.Max(0, beats.Count - 1)];
        for (var i = 1; i < beats.Count; i++) rr[i - 1] = beats[i].Time - beats[i - 1].Time;
        return rr;
    }

    public static double CoefficientOfVariation(IReadOnlyList<double> x)
    {
        var mean = x.Average();
        var sd = Math.Sqrt(x.Sum(v => (v - mean) * (v - mean)) / x.Count);
        return sd / mean;
    }
}
