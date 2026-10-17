using PatientVision.Core.Domain;
using PatientVision.Core.Waveforms;
using static PatientVision.Core.Tests.Waveforms.WaveTestKit;

namespace PatientVision.Core.Tests.Waveforms;

public sealed class HemodynamicsTests
{
    [Fact]
    public void ConceptDefaults_PressuresAndPlethStayWithinTheirSetValues()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        Run(engine, state, 60);

        var abp = Tail(engine, WaveChannel.Abp, 30);
        Assert.InRange(abp.Min(), state.Abp.Diastolic - 3, state.Abp.Diastolic + 2);
        Assert.InRange(abp.Max(), state.Abp.Systolic - 2, state.Abp.Systolic + 4);

        var pap = Tail(engine, WaveChannel.Pap, 30);
        Assert.InRange(pap.Min(), state.Pap.Diastolic - 3, state.Pap.Diastolic + 2);
        Assert.InRange(pap.Max(), state.Pap.Systolic - 2, state.Pap.Systolic + 4);

        var pleth = Tail(engine, WaveChannel.Pleth, 30);
        Assert.InRange(pleth.Min(), -0.05f, 0.05f);
        Assert.InRange(pleth.Max(), 0.95f, 1.15f);

        var cvp = Tail(engine, WaveChannel.Cvp, 30);
        Assert.InRange(cvp.Average(v => (double)v), state.Cvp - 1.5, state.Cvp + 1.5);
        Assert.InRange(cvp.Max() - cvp.Min(), 4, 12);
    }

    [Fact]
    public void PulsesFollowTheR_WithTransitDelays()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.PvcPerMin = 0;
        var beats = RunCollectingBeats(engine, state, 12);
        var r = beats[^3].Time;

        double PeakAfter(WaveChannel channel)
        {
            var ring = engine.GetRing(channel);
            var from = (long)(r * engine.SampleRate);
            var best = from;
            for (var k = from; k < from + engine.SampleRate * 0.8; k++) if (ring[k] > ring[best]) best = k;
            return best / (double)engine.SampleRate - r;
        }

        Assert.InRange(PeakAfter(WaveChannel.Abp), 0.25, 0.37);
        Assert.InRange(PeakAfter(WaveChannel.Pleth), 0.36, 0.48);
        Assert.InRange(PeakAfter(WaveChannel.Pap), 0.22, 0.34);
    }

    [Fact]
    public void Pleth_ScalesWithPerfusionIndex()
    {
        double Amplitude(double pi)
        {
            var engine = new WaveformEngine();
            var state = new MonitorState();
            state.Spo2.PerfusionIndex = pi;
            Run(engine, state, 10);
            var p = Tail(engine, WaveChannel.Pleth, 5);
            return p.Max() - p.Min();
        }

        var low = Amplitude(0.3);
        var normal = Amplitude(1.0);
        var high = Amplitude(4.0);
        Assert.True(low < 0.8 * normal && normal < high, $"{low:F2} {normal:F2} {high:F2}");
    }

    [Fact]
    public void Fibrillation_StopsPulses_AndArterialPressureDecaysTowardsArrestLevel()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        Run(engine, state, 10);
        state.Ecg.Rhythm = EcgRhythm.VentricularFibrillation;
        Run(engine, state, 12);

        var abp = Tail(engine, WaveChannel.Abp, 2);
        Assert.InRange(abp.Max(), HemodynamicSynth.ArrestPressure - 2, HemodynamicSynth.ArrestPressure + 3);
        var pleth = Tail(engine, WaveChannel.Pleth, 2);
        Assert.True(pleth.Max() - pleth.Min() < 0.08f);
    }

    [Fact]
    public void VentricularTachycardia_ReducesPulsePressure()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.Rhythm = EcgRhythm.VentricularTachycardia;
        state.Ecg.HeartRate = 170;
        Run(engine, state, 15);
        var abp = Tail(engine, WaveChannel.Abp, 5);
        var pulse = abp.Max() - abp.Min();
        Assert.InRange(pulse, 5, 0.6 * (state.Abp.Systolic - state.Abp.Diastolic));
    }

    [Fact]
    public void Cpr_DrivesCompressionPulses_WithoutBeats()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ecg.Rhythm = EcgRhythm.VentricularFibrillation;
        state.Ecg.CprActive = true;
        state.Ecg.CprRatePerMin = 110;
        Run(engine, state, 10);
        var beats = RunCollectingBeats(engine, state, 30);
        Assert.Empty(beats);

        var abp = Tail(engine, WaveChannel.Abp, 30);
        var peaks = 0;
        for (var k = 1; k < abp.Length - 1; k++)
            if (abp[k] > 40 && abp[k] >= abp[k - 1] && abp[k] > abp[k + 1]) peaks++;
        Assert.InRange(peaks, 55 - 2, 55 + 2);
        Assert.True(Tail(engine, WaveChannel.Pleth, 5).Max() > 0.2f);
    }
}
