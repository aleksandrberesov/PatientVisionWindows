using PatientVision.Core.Domain;
using PatientVision.Core.Waveforms;
using static PatientVision.Core.Tests.Waveforms.WaveTestKit;

namespace PatientVision.Core.Tests.Waveforms;

public sealed class RecordedRhythmTests
{
    private static MonitorState RecordedState(string pathology)
    {
        var state = new MonitorState();
        state.Ecg.Rhythm = EcgRhythm.Recorded;
        state.Ecg.RecordedPathology = pathology;
        return state;
    }

    [Fact]
    public void LoadedRhythm_IsKnown_AndMissingOnesFallBackToSinus()
    {
        var engine = new WaveformEngine();
        engine.LoadRecordedRhythm("ecg00063", 500, SyntheticRecording.Leads(500, 75, 8, withLeadII: true));
        Assert.True(engine.HasRecordedRhythm("ecg00063"));
        Assert.True(engine.HasRecordedRhythm("ECG00063"));
        Assert.False(engine.HasRecordedRhythm("ecg00010"));

        var beats = RunCollectingBeats(engine, RecordedState("ecg00010"), 20);
        Assert.Null(engine.MeasuredHeartRate);
        Assert.InRange(beats.Count, 17, 22);
    }

    [Fact]
    public void Playback_ResamplesDerivesLeadsAndMeasuresRate()
    {
        var engine = new WaveformEngine();
        // 250 Hz, leads I and III only: II and the Goldberger leads must be derived, V1/V3-V5 projected.
        engine.LoadRecordedRhythm("rec75", 250, SyntheticRecording.Leads(250, 75, 8, withLeadII: false));
        var state = RecordedState("rec75");
        Run(engine, state, 2);
        var beats = RunCollectingBeats(engine, state, 32);

        Assert.NotNull(engine.MeasuredHeartRate);
        Assert.Equal(75, engine.MeasuredHeartRate!.Value, 0);
        Assert.InRange(beats.Count, 40 - 1, 40 + 1);
        Assert.All(beats, b => Assert.Equal(BeatKind.Normal, b.Kind));

        var i = Tail(engine, WaveChannel.EcgI, 16);
        var ii = Tail(engine, WaveChannel.EcgII, 16);
        var iii = Tail(engine, WaveChannel.EcgIII, 16);
        var avr = Tail(engine, WaveChannel.EcgAVR, 16);
        var avf = Tail(engine, WaveChannel.EcgAVF, 16);
        for (var k = 0; k < i.Length; k++)
        {
            Assert.Equal(ii[k] - i[k], iii[k], 4);
            Assert.Equal(-(i[k] + ii[k]) / 2, avr[k], 4);
            Assert.Equal(ii[k] - i[k] / 2, avf[k], 4);
        }
        // Lead II peaks at 1.1 mV in the source (I 0.6 + III 0.5).
        Assert.InRange(ii.Max(), 1.0f, 1.15f);

        // One common loop: 8 s at 500 Hz = 4000 samples, identical every loop for every lead.
        foreach (var lead in new[] { WaveChannel.EcgII, WaveChannel.EcgV1, WaveChannel.EcgV4 })
        {
            var x = Tail(engine, lead, 16);
            for (var k = 0; k < 4000; k++) Assert.Equal(x[k], x[k + 4000]);
        }
        Assert.True(Tail(engine, WaveChannel.EcgV1, 8).Min() < -0.3f, "V1 is projected from V2 / V6");
    }

    [Theory]
    [InlineData(250)]
    [InlineData(500)]
    [InlineData(1000)]
    public void Resampling_PreservesTheWaveform(int sourceRate)
    {
        const double hz = 2.0;
        var engine = new WaveformEngine();
        engine.LoadRecordedRhythm("sine", sourceRate,
            new Dictionary<string, int[]> { ["I"] = SyntheticRecording.SineAdc(sourceRate, hz, 2.0) });
        Run(engine, RecordedState("sine"), 4);

        var ring = engine.GetRing(WaveChannel.EcgI);
        for (var n = ring.Oldest; n < ring.Count; n++)
        {
            var expected = SyntheticRecording.Sine(n / (double)engine.SampleRate, hz);
            Assert.InRange(ring[n], expected - 0.012, expected + 0.012);
        }
    }

    [Fact]
    public void Leads_OfDifferentLength_ShareTheShortestLoop()
    {
        var engine = new WaveformEngine();
        var leads = SyntheticRecording.Leads(500, 60, 6, withLeadII: true);
        leads["II"] = leads["II"][..2500];
        engine.LoadRecordedRhythm("short", 500, leads);
        Run(engine, RecordedState("short"), 12);

        var i = Tail(engine, WaveChannel.EcgI, 10);
        for (var k = 0; k < i.Length - 2500; k++) Assert.Equal(i[k], i[k + 2500]);
    }

    [Fact]
    public void Pulses_FollowTheRecordedRPeaks()
    {
        var engine = new WaveformEngine();
        engine.LoadRecordedRhythm("rec90", 500, SyntheticRecording.Leads(500, 90, 10, withLeadII: true));
        var state = RecordedState("rec90");
        Run(engine, state, 20);

        var abp = Tail(engine, WaveChannel.Abp, 20);
        var peaks = 0;
        var mid = (state.Abp.Systolic + state.Abp.Diastolic) / 2;
        for (var k = 1; k < abp.Length; k++) if (abp[k - 1] < mid && abp[k] >= mid) peaks++;
        Assert.InRange(peaks, 30 - 1, 30 + 1);
    }

    [Fact]
    public void RecordingWithoutBeats_IsPulseless()
    {
        var engine = new WaveformEngine();
        // 7 Hz chaotic-looking content: R-R far below 180 ms, so no valid rate.
        engine.LoadRecordedRhythm("vf", 500,
            new Dictionary<string, int[]> { ["II"] = SyntheticRecording.SineAdc(500, 7.0, 4.0) });
        var beats = RunCollectingBeats(engine, RecordedState("vf"), 15);

        Assert.Null(engine.MeasuredHeartRate);
        Assert.Empty(beats);
        Assert.True(Tail(engine, WaveChannel.Abp, 2).Max() < 20);
    }
}
