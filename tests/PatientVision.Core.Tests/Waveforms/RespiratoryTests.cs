using PatientVision.Core.Domain;
using PatientVision.Core.Waveforms;
using static PatientVision.Core.Tests.Waveforms.WaveTestKit;

namespace PatientVision.Core.Tests.Waveforms;

public sealed class RespiratoryTests
{
    [Fact]
    public void ConceptDefaults_PawUsesVisibleBaseline_Co2AndFlowMatchSettings()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        Run(engine, state, 30);

        var paw = Tail(engine, WaveChannel.Paw, 15);
        Assert.Equal(state.Ventilation.Pip, paw.Max(), 0);
        Assert.Equal(0.3 * state.Ventilation.Pip, paw.Min(), 1);

        var co2 = Tail(engine, WaveChannel.Co2, 15);
        Assert.Equal(state.Co2.EtCo2, co2.Max(), 0);
        Assert.Equal(state.Co2.ImCo2, co2.Min(), 1);

        // Square inspiratory flow = Vt / Ti with I:E 1:2 at 20/min (Ti = 1 s): 0.202 L/s = 12.1 L/min.
        var flow = Tail(engine, WaveChannel.Flow, 15);
        Assert.InRange(flow.Max(), 11.6f, 12.6f);
        Assert.InRange(flow.Min(), -26f, -18f);

        var resp = Tail(engine, WaveChannel.Resp, 15);
        Assert.InRange(resp.Min(), 0.05f, 0.15f);
        Assert.InRange(resp.Max(), 0.85f, 0.95f);
    }

    [Fact]
    public void Paw_UsesPeepWhenItIsClearlyBelowPip()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ventilation.Pip = 25;
        state.Ventilation.Peep = 5;
        Run(engine, state, 15);
        var paw = Tail(engine, WaveChannel.Paw, 10);
        Assert.Equal(25, paw.Max(), 0);
        Assert.Equal(5, paw.Min(), 1);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(12)]
    public void BreathCount_MatchesRespiratoryRate(double rate)
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ventilation.RespRate = rate;
        Run(engine, state, 35);

        var co2 = Tail(engine, WaveChannel.Co2, 30);
        var threshold = (state.Co2.EtCo2 + state.Co2.ImCo2) / 2;
        var upstrokes = 0;
        for (var k = 1; k < co2.Length; k++) if (co2[k - 1] < threshold && co2[k] >= threshold) upstrokes++;
        Assert.InRange(upstrokes, rate / 2 - 1, rate / 2 + 1);
    }

    [Fact]
    public void RespRateZero_FallsBackToAwRr()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Ventilation.RespRate = 0;
        state.Co2.AwRr = 15;
        Run(engine, state, 10);
        var co2 = Tail(engine, WaveChannel.Co2, 8);
        Assert.True(co2.Max() - co2.Min() > 30);
    }

    [Fact]
    public void Apnea_RelaxesEveryChannelToItsBaseline()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        Run(engine, state, 10);
        state.Ventilation.RespRate = 0;
        state.Co2.AwRr = 0;
        Run(engine, state, 8);

        var co2 = Tail(engine, WaveChannel.Co2, 2);
        Assert.InRange(co2.Max(), state.Co2.ImCo2 - 0.5f, state.Co2.ImCo2 + 0.5f);
        Assert.InRange(Tail(engine, WaveChannel.Flow, 2).Max(v => Math.Abs(v)), 0f, 0.2f);
        var paw = Tail(engine, WaveChannel.Paw, 2);
        Assert.InRange(paw.Max() - paw.Min(), 0f, 0.1f);

        // Breathing resumes from the baseline without a jump.
        state.Ventilation.RespRate = 20;
        Run(engine, state, 1);
        var resumed = Tail(engine, WaveChannel.Co2, 1.2);
        for (var k = 1; k < resumed.Length; k++) Assert.True(Math.Abs(resumed[k] - resumed[k - 1]) < 2.5f);
    }

    [Fact]
    public void SharkFin_HasNoFlatPlateau()
    {
        var normal = CapnoRiseTime(CapnoShape.Normal);
        var shark = CapnoRiseTime(CapnoShape.SharkFin);
        Assert.True(shark > 3 * normal, $"rise {normal:F2} s vs shark fin {shark:F2} s");
    }

    [Fact]
    public void IrregularCapnogram_VariesBreathToBreath()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Co2.Shape = CapnoShape.Irregular;
        Run(engine, state, 60);
        var co2 = Tail(engine, WaveChannel.Co2, 50);
        var threshold = (state.Co2.EtCo2 + state.Co2.ImCo2) / 2;
        var starts = new List<int>();
        for (var k = 1; k < co2.Length; k++) if (co2[k - 1] < threshold && co2[k] >= threshold) starts.Add(k);
        var periods = starts.Zip(starts.Skip(1), (a, b) => (double)(b - a)).ToList();
        Assert.True(CoefficientOfVariation(periods) > 0.08);
    }

    /// <summary>Time for CO2 to climb from 10 % to 90 % of its swing.</summary>
    private static double CapnoRiseTime(CapnoShape shape)
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        state.Co2.Shape = shape;
        Run(engine, state, 12);
        var co2 = Tail(engine, WaveChannel.Co2, 6);
        var lo = state.Co2.ImCo2 + 0.1 * (state.Co2.EtCo2 - state.Co2.ImCo2);
        var hi = state.Co2.ImCo2 + 0.9 * (state.Co2.EtCo2 - state.Co2.ImCo2);
        var k = 1;
        while (!(co2[k - 1] < lo && co2[k] >= lo)) k++;
        var start = k;
        while (co2[k] < hi) k++;
        return (k - start) / (double)engine.SampleRate;
    }
}
