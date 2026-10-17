using PatientVision.Core.Domain;
using PatientVision.Core.Waveforms;
using Xunit.Abstractions;
using static PatientVision.Core.Tests.Waveforms.WaveTestKit;

namespace PatientVision.Core.Tests.Waveforms;

public sealed class BeatSchedulingTests
{
    private readonly ITestOutputHelper _output;

    public BeatSchedulingTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData(EcgRhythm.Sinus, 60, 0, 2)]
    [InlineData(EcgRhythm.Sinus, 60, 3, 2)]
    [InlineData(EcgRhythm.Sinus, 150, 0, 3)]
    [InlineData(EcgRhythm.Svt, 180, 0, 2)]
    [InlineData(EcgRhythm.AtrialFlutter, 150, 0, 2)]
    [InlineData(EcgRhythm.AtrialFlutter, 75, 0, 2)]
    [InlineData(EcgRhythm.VentricularTachycardia, 170, 0, 2)]
    [InlineData(EcgRhythm.CompleteAvBlock, 40, 0, 2)]
    [InlineData(EcgRhythm.Paced, 70, 0, 1)]
    [InlineData(EcgRhythm.AtrialFibrillation, 100, 0, 12)]
    public void BeatCount_MatchesHeartRate(EcgRhythm rhythm, double hr, int pvcPerMin, int tolerance)
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.Rhythm = rhythm;
        state.Ecg.HeartRate = hr;
        state.Ecg.PvcPerMin = pvcPerMin;
        Run(engine, state, 5);

        var beats = RunCollectingBeats(engine, state, 60);
        Assert.InRange(beats.Count, hr - tolerance, hr + tolerance);
    }

    [Fact]
    public void Beats_AreSampleAccurateAndOrdered()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        var beats = RunCollectingBeats(engine, state, 20);

        Assert.True(beats.Count > 15);
        for (var i = 1; i < beats.Count; i++) Assert.True(beats[i].Time > beats[i - 1].Time);
        Assert.All(beats, b => Assert.True(b.Time <= engine.Time));
        // R peak of a normal beat sits on the ECG maximum (within one sample).
        var ring = engine.GetRing(WaveChannel.EcgII);
        var normal = beats.Last(b => b.Kind == BeatKind.Normal && b.Time < engine.Time - 1);
        var idx = (long)Math.Round(normal.Time * engine.SampleRate);
        var best = idx;
        for (var k = idx - 10; k <= idx + 10; k++) if (ring[k] > ring[best]) best = k;
        Assert.InRange(best - idx, -1, 1);
    }

    [Fact]
    public void HeartRateChange_ChangesSpeedNotPhase_AndNeverRewritesHistory()
    {
        var reference = new WaveformEngine();
        var changed = new WaveformEngine();
        var sRef = new MonitorState();
        var sChg = new MonitorState();
        sRef.Ecg.PvcPerMin = sChg.Ecg.PvcPerMin = 0;
        Run(reference, sRef, 10);
        Run(changed, sChg, 10);

        // Step until a beat has just happened, then 0.35 s more: mid-cycle, next beat not yet committed.
        var last = double.NaN;
        void OnBeat(BeatEvent e) => last = e.Time;
        changed.Beat += OnBeat;
        while (double.IsNaN(last) || changed.Time < last + 0.35)
        {
            reference.Advance(Frame, sRef);
            changed.Advance(Frame, sChg);
        }
        changed.Beat -= OnBeat;
        var tc = changed.Time;
        var countAtChange = changed.GetRing(WaveChannel.EcgII).Count;
        var before = Tail(changed, WaveChannel.EcgII, 9);
        Assert.Equal(Tail(reference, WaveChannel.EcgII, 9), before);

        sChg.Ecg.HeartRate = 120;
        var refBeats = RunCollectingBeats(reference, sRef, 3);
        var chgBeats = RunCollectingBeats(changed, sChg, 3);

        // History is untouched: the samples written before the change are still in the ring unchanged.
        var ring = changed.GetRing(WaveChannel.EcgII);
        var start = countAtChange - before.Length;
        for (var k = 0; k < before.Length; k++) Assert.Equal(before[k], ring[start + k]);

        // The remaining part of the cycle runs at double speed: the pacemaker firing (R - lead) moves
        // to tc + (fire_ref - tc) / 2.
        var lead = CardiacScheduler.ConductionLead;
        var expected = tc + (refBeats[0].Time - lead - tc) / 2 + lead;
        Assert.Equal(expected, chgBeats[0].Time, 2);
        Assert.InRange(chgBeats[1].Time - chgBeats[0].Time, 0.45, 0.55);
    }

    [Theory]
    [InlineData(EcgRhythm.VentricularFibrillation)]
    [InlineData(EcgRhythm.Asystole)]
    public void PulselessRhythms_WithoutQrs_RaiseNoBeats(EcgRhythm rhythm)
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.Rhythm = rhythm;
        Assert.Empty(RunCollectingBeats(engine, state, 30));
    }

    [Fact]
    public void AtrialFibrillation_IsIrregularlyIrregular_SinusIsNot()
    {
        var af = new WaveformEngine();
        var sinus = new WaveformEngine();
        var sAf = new MonitorState();
        var sSinus = new MonitorState();
        sAf.Ecg.Rhythm = EcgRhythm.AtrialFibrillation;
        sAf.Ecg.HeartRate = sSinus.Ecg.HeartRate = 100;
        sAf.Ecg.PvcPerMin = sSinus.Ecg.PvcPerMin = 0;

        var afRr = Intervals(RunCollectingBeats(af, sAf, 60));
        var sinusRr = Intervals(RunCollectingBeats(sinus, sSinus, 60));

        Assert.True(CoefficientOfVariation(afRr) > 0.12, $"AF CV {CoefficientOfVariation(afRr):F3}");
        Assert.True(CoefficientOfVariation(sinusRr) < 0.05, $"sinus CV {CoefficientOfVariation(sinusRr):F3}");
        Assert.True(afRr.Min() >= 0.25);
    }

    [Fact]
    public void Pvcs_MatchRequestedRate_WithFullCompensatoryPause()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.HeartRate = 72;
        state.Ecg.PvcPerMin = 6;
        var beats = RunCollectingBeats(engine, state, 180);

        var pvcs = beats.Count(b => b.Kind == BeatKind.Ventricular);
        Assert.InRange(pvcs, 18 - 4, 18 + 4);
        Assert.InRange(beats.Count, 3 * 72 - 4, 3 * 72 + 4);

        var rr = 60.0 / 72;
        for (var i = 1; i < beats.Count - 1; i++)
        {
            if (beats[i].Kind != BeatKind.Ventricular) continue;
            var pre = beats[i - 1];
            var post = beats[i + 1];
            Assert.Equal(BeatKind.Normal, pre.Kind);
            Assert.Equal(BeatKind.Normal, post.Kind);
            Assert.InRange(post.Time - pre.Time, 2 * rr * 0.92, 2 * rr * 1.08);
            Assert.InRange(beats[i].Time - pre.Time, 0.5 * rr, 0.75 * rr);
        }
    }

    [Theory]
    [InlineData(150, 2)]
    [InlineData(100, 3)]
    [InlineData(75, 4)]
    [InlineData(40, 4)]
    public void Flutter_ConductsEveryNthWave(double hr, int ratio) =>
        Assert.Equal(ratio, CardiacScheduler.FlutterRatio(hr));

    [Fact]
    public void Torsades_RaisesVentricularBeats()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.Rhythm = EcgRhythm.Torsades;
        var beats = RunCollectingBeats(engine, state, 30);
        Assert.InRange(beats.Count, 30 * 250 / 60 - 15, 30 * 250 / 60 + 15);
        Assert.All(beats, b => Assert.Equal(BeatKind.Ventricular, b.Kind));
    }

    [Fact]
    public void SameSeedAndSteps_AreDeterministic_OtherSeedDiffers()
    {
        float[][] Capture(int seed)
        {
            var engine = new WaveformEngine(seed: seed);
            var state = new MonitorState();
            state.Ecg.Rhythm = EcgRhythm.AtrialFibrillation;
            state.Co2.Shape = CapnoShape.Irregular;
            var rnd = new Random(7);
            for (var i = 0; i < 600; i++) engine.Advance(0.005 + rnd.NextDouble() * 0.03, state);
            return Enum.GetValues<WaveChannel>().Select(c => Tail(engine, c, 8)).ToArray();
        }

        var a = Capture(11);
        var b = Capture(11);
        var c = Capture(12);
        for (var k = 0; k < a.Length; k++) Assert.Equal(a[k], b[k]);
        Assert.NotEqual(a[(int)WaveChannel.EcgII], c[(int)WaveChannel.EcgII]);
    }

    [Fact]
    public void Reset_RestartsTheSameSimulation()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        Run(engine, state, 5);
        var first = Tail(engine, WaveChannel.EcgII, 5);

        engine.Reset();
        Assert.Equal(0, engine.Time);
        Assert.Equal(0, engine.GetRing(WaveChannel.EcgII).Count);
        Run(engine, state, 5);
        Assert.Equal(first, Tail(engine, WaveChannel.EcgII, 5));
    }

    [Fact]
    public void Advance_ForOneSecond_IsFastAndAllocationFree()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.CprActive = true;
        var beats = 0;
        engine.Beat += _ => beats++;
        // Long warm-up so tiered JIT has promoted the sample loop before measuring.
        for (var i = 0; i < 120; i++) engine.Advance(1.0, state);

        // Tiered-JIT promotions can still allocate a few KB on this thread at an arbitrary moment,
        // so measure several rounds and require at least one fully allocation-free round.
        var sw = new System.Diagnostics.Stopwatch();
        const int rounds = 3, callsPerRound = 20, calls = rounds * callsPerRound;
        var allocated = long.MaxValue;
        for (var r = 0; r < rounds; r++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            sw.Start();
            for (var i = 0; i < callsPerRound; i++) engine.Advance(1.0, state);
            sw.Stop();
            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        var avgMs = sw.Elapsed.TotalMilliseconds / calls;
        _output.WriteLine($"Advance(1.0): {avgMs:F3} ms average, {allocated} bytes allocated");
        Assert.True(avgMs < 5.0, $"Advance(1.0) took {avgMs:F2} ms on average");
        Assert.Equal(0, allocated);
        Assert.True(beats > 60);
    }
}
