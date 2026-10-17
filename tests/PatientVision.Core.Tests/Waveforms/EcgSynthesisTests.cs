using PatientVision.Core.Domain;
using PatientVision.Core.Waveforms;
using static PatientVision.Core.Tests.Waveforms.WaveTestKit;

namespace PatientVision.Core.Tests.Waveforms;

public sealed class EcgSynthesisTests
{
    [Theory]
    [InlineData(EcgRhythm.Sinus, false)]
    [InlineData(EcgRhythm.AtrialFibrillation, false)]
    [InlineData(EcgRhythm.VentricularTachycardia, false)]
    [InlineData(EcgRhythm.VentricularFibrillation, true)]
    [InlineData(EcgRhythm.Torsades, false)]
    [InlineData(EcgRhythm.Paced, false)]
    public void LimbLeads_SatisfyEinthovenAndGoldberger(EcgRhythm rhythm, bool cpr)
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.Rhythm = rhythm;
        state.Ecg.CprActive = cpr;
        Run(engine, state, 8);

        var i = Tail(engine, WaveChannel.EcgI, 6);
        var ii = Tail(engine, WaveChannel.EcgII, 6);
        var iii = Tail(engine, WaveChannel.EcgIII, 6);
        var avr = Tail(engine, WaveChannel.EcgAVR, 6);
        var avl = Tail(engine, WaveChannel.EcgAVL, 6);
        var avf = Tail(engine, WaveChannel.EcgAVF, 6);
        for (var k = 0; k < i.Length; k++)
        {
            Assert.Equal(ii[k] - i[k], iii[k], 5);
            Assert.Equal(-(i[k] + ii[k]) / 2, avr[k], 5);
            Assert.Equal((2 * i[k] - ii[k]) / 2, avl[k], 5);
            Assert.Equal((2 * ii[k] - i[k]) / 2, avf[k], 5);
        }
        Assert.True(ii.Max() - ii.Min() > 0.3f, "the lead must carry a signal");
    }

    [Fact]
    public void SinusBeat_HasConceptAmplitudesInLeadsIAndII()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.PvcPerMin = 0;
        Run(engine, state, 10);

        var i = Tail(engine, WaveChannel.EcgI, 4);
        var ii = Tail(engine, WaveChannel.EcgII, 4);
        Assert.InRange(ii.Max(), 0.95f, 1.12f);
        Assert.InRange(i.Max(), 0.95f, 1.12f);
        Assert.InRange(ii.Min(), -0.30f, -0.15f);
    }

    [Fact]
    public void Amplitude_ScalesWithAmplitudeMv()
    {
        var a = new WaveformEngine();
        var b = new WaveformEngine();
        var sa = new MonitorState();
        var sb = new MonitorState();
        sa.Ecg.PvcPerMin = sb.Ecg.PvcPerMin = 0;
        sb.Ecg.AmplitudeMv = 2.0;
        Run(a, sa, 6);
        Run(b, sb, 6);
        Assert.Equal(2.0, Tail(b, WaveChannel.EcgII, 4).Max() / Tail(a, WaveChannel.EcgII, 4).Max(), 1);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(140)]
    public void QrsWidth_IsIndependentOfRate_AndTWaveFollowsBazett(double hr)
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.PvcPerMin = 0;
        state.Ecg.HeartRate = hr;
        var beats = RunCollectingBeats(engine, state, 12);
        var ring = engine.GetRing(WaveChannel.EcgII);

        var r = beats[^3].Time;
        var rIndex = (long)Math.Round(r * engine.SampleRate);
        // QRS: run around R where |II| leaves the baseline by more than 0.04 mV (zero crossings
        // between q, R and S shorter than 8 ms are bridged).
        bool Active(long k) => Enumerable.Range(0, 4).Any(d => Math.Abs(ring[k + d]) > 0.04f);
        long lo = rIndex, hi = rIndex;
        while (Active(lo - 4)) lo--;
        while (Active(hi + 1)) hi++;
        var qrsMs = (hi - lo) * 1000.0 / engine.SampleRate;
        Assert.InRange(qrsMs, 70, 100);

        // T peak: maximum of II between 120 ms after R and 60 % of the RR.
        var rr = 60.0 / hr;
        var from = rIndex + (long)(0.12 * engine.SampleRate);
        var to = rIndex + (long)(0.6 * rr * engine.SampleRate);
        var tPeak = from;
        for (var k = from; k < to; k++) if (ring[k] > ring[tPeak]) tPeak = k;
        var tDelay = (tPeak - rIndex) / (double)engine.SampleRate;
        Assert.InRange(tDelay, 0.27 * Math.Sqrt(rr) - 0.03, 0.27 * Math.Sqrt(rr) + 0.03);
    }

    [Fact]
    public void LeadsOff_BlanksEveryEcgLeadOnly()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.LeadsOff = true;
        Run(engine, state, 2);

        foreach (var lead in WaveChannels.EcgLeads)
            Assert.All(Tail(engine, lead, 1), v => Assert.True(float.IsNaN(v)));
        Assert.All(Tail(engine, WaveChannel.Pleth, 1), v => Assert.False(float.IsNaN(v)));
        Assert.All(Tail(engine, WaveChannel.Abp, 1), v => Assert.False(float.IsNaN(v)));
    }

    [Fact]
    public void SensorOff_BlanksPlethOnly()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Spo2.SensorOff = true;
        Run(engine, state, 2);

        Assert.All(Tail(engine, WaveChannel.Pleth, 1), v => Assert.True(float.IsNaN(v)));
        Assert.All(Tail(engine, WaveChannel.EcgII, 1), v => Assert.False(float.IsNaN(v)));
    }

    [Fact]
    public void Asystole_IsNearlyFlat()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.Rhythm = EcgRhythm.Asystole;
        var beats = RunCollectingBeats(engine, state, 20);
        var ii = Tail(engine, WaveChannel.EcgII, 10);

        Assert.Empty(beats);
        Assert.True(ii.Max() - ii.Min() < 0.12f);
    }

    [Fact]
    public void Paced_ShowsPacerSpikeBeforeEveryBeat()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.Rhythm = EcgRhythm.Paced;
        state.Ecg.HeartRate = 70;
        var beats = RunCollectingBeats(engine, state, 10);
        var ring = engine.GetRing(WaveChannel.EcgII);

        Assert.All(beats.Skip(1), b => Assert.Equal(BeatKind.Paced, b.Kind));
        var spike = (long)Math.Round((beats[^2].Time + BeatMorphology.PacerSpikeOffset) * engine.SampleRate);
        var max = Enumerable.Range(-1, 3).Max(d => ring[spike + d]);
        Assert.True(max > 1.5f, $"pacer spike {max} mV");
    }
}
