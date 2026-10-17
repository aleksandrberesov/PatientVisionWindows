using PatientVision.Core.Alarms;
using PatientVision.Core.Domain;
using PatientVision.Core.Simulation;

namespace PatientVision.Core.Tests.Simulation;

public sealed class NbpCycleTests
{
    private static readonly DateTime T0 = new(2026, 10, 17, 9, 0, 0);

    private sealed class Rig
    {
        public Rig(NbpMode mode = NbpMode.Manual, int noise = 0, int seed = 1)
        {
            Cycle = new NbpCycle(seed) { NoiseMmHg = noise };
            State.Nbp.Mode = mode;
        }

        public MonitorState State { get; } = new();

        public NbpCycle Cycle { get; }

        public DateTime Now { get; private set; } = T0;

        public double Elapsed { get; private set; }

        public void Run(double seconds, double dt = 0.1, Action? perFrame = null)
        {
            var frames = (int)Math.Round(seconds / dt);
            for (var i = 0; i < frames; i++)
            {
                Elapsed += dt;
                Now = T0.AddSeconds(Elapsed);
                Cycle.Tick(State, dt, Now);
                perFrame?.Invoke();
            }
        }

        /// <summary>Run until the running measurement ends; returns its duration in seconds.</summary>
        public double RunToCompletion(List<double>? cuff = null)
        {
            var start = Elapsed;
            while (State.Nbp.Measuring && Elapsed - start < 120)
            {
                Run(0.1);
                if (State.Nbp.Measuring) cuff?.Add(State.Nbp.CuffPressure);
            }
            return Elapsed - start;
        }

        public void StartStop() => Cycle.StartStop(State, Now);
    }

    [Fact]
    public void ManualMeasurementTakesAbout30SecondsAndMeasuresAbp()
    {
        var rig = new Rig();
        rig.State.Abp.Systolic = 132;
        rig.State.Abp.Diastolic = 84;
        rig.StartStop();
        Assert.True(rig.State.Nbp.Measuring);

        var duration = rig.RunToCompletion();

        Assert.InRange(duration, 25, 35);
        var nbp = rig.State.Nbp;
        Assert.False(nbp.Measuring);
        Assert.Equal(0, nbp.CuffPressure);
        Assert.Equal(132, nbp.Systolic);
        Assert.Equal(84, nbp.Diastolic);
        Assert.Equal(100, nbp.Mean); // 84 + 48 / 3
        Assert.Equal(rig.Now, nbp.LastMeasured);
    }

    [Fact]
    public void CuffInflatesToSystolicPlus30ThenDeflatesStepwise()
    {
        var rig = new Rig();
        rig.StartStop();
        var cuff = new List<double>();
        rig.RunToCompletion(cuff);

        var peak = cuff.Max();
        var peakIndex = cuff.IndexOf(peak);
        Assert.InRange(peak, 145, 150.5); // ABP 120 + 30
        for (var i = peakIndex + 1; i < cuff.Count; i++) Assert.True(cuff[i] <= cuff[i - 1] + 1e-9);

        var plateaus = cuff.Skip(peakIndex).Select(p => Math.Round(p, 3)).GroupBy(p => p).Count(g => g.Count() >= 5);
        Assert.InRange(plateaus, NbpCycle.DeflateSteps - 1, NbpCycle.DeflateSteps + 1);
        Assert.True(cuff[^1] < 80 && cuff[^1] >= 0);
    }

    [Fact]
    public void ResultNoiseIsSmallAndDeterministic()
    {
        double[] Measure(int seed)
        {
            var rig = new Rig(noise: 3, seed: seed);
            var results = new List<double>();
            for (var i = 0; i < 6; i++)
            {
                rig.StartStop();
                rig.RunToCompletion();
                results.Add(rig.State.Nbp.Systolic);
                results.Add(rig.State.Nbp.Diastolic);
                Assert.Equal(rig.State.Nbp.Mean,
                    Math.Round(rig.State.Nbp.Diastolic + (rig.State.Nbp.Systolic - rig.State.Nbp.Diastolic) / 3.0,
                        MidpointRounding.AwayFromZero));
            }
            return results.ToArray();
        }

        var a = Measure(7);
        Assert.Equal(a, Measure(7));
        Assert.All(a.Where((_, i) => i % 2 == 0), sys => Assert.InRange(sys, 117, 123));
        Assert.All(a.Where((_, i) => i % 2 == 1), dia => Assert.InRange(dia, 77, 83));
        Assert.True(a.Distinct().Count() > 2);
    }

    [Fact]
    public void StartStopAbortsARunningMeasurement()
    {
        var rig = new Rig();
        var last = rig.State.Nbp.LastMeasured;
        rig.StartStop();
        rig.Run(10);
        Assert.True(rig.State.Nbp.CuffPressure > 0);

        rig.StartStop();

        var nbp = rig.State.Nbp;
        Assert.False(nbp.Measuring);
        Assert.Equal(0, nbp.CuffPressure);
        Assert.Equal(120, nbp.Systolic);
        Assert.Equal(80, nbp.Diastolic);
        Assert.Equal(94, nbp.Mean);
        Assert.Equal(last, nbp.LastMeasured);
        rig.Run(60);
        Assert.False(nbp.Measuring);
    }

    [Theory]
    [InlineData(EcgRhythm.VentricularFibrillation)]
    [InlineData(EcgRhythm.Torsades)]
    [InlineData(EcgRhythm.Asystole)]
    public void PulselessPatientGivesNoResult(EcgRhythm rhythm)
    {
        var rig = new Rig();
        rig.State.Ecg.Rhythm = rhythm;
        rig.StartStop();
        var duration = rig.RunToCompletion();

        Assert.InRange(duration, 25, 35);
        var nbp = rig.State.Nbp;
        Assert.True(double.IsNaN(nbp.Systolic));
        Assert.True(double.IsNaN(nbp.Diastolic));
        Assert.True(double.IsNaN(nbp.MeanOrComputed));
        Assert.Equal(rig.Now, nbp.LastMeasured);

        var engine = new AlarmEngine { OnsetDelaySeconds = 0 };
        engine.Evaluate(rig.State, 0.1, rig.Now);
        Assert.Contains(rig.State.Alarms, a => a.Code == AlarmCodes.NbpFailed);
    }

    [Fact]
    public void FlatAbpOrCprGivesNoResult()
    {
        var rig = new Rig();
        rig.State.Abp.Systolic = 20;
        rig.State.Abp.Diastolic = 16;
        rig.StartStop();
        rig.RunToCompletion();
        Assert.True(double.IsNaN(rig.State.Nbp.Systolic));

        rig.State.Abp.Systolic = 70;
        rig.State.Ecg.CprActive = true;
        rig.StartStop();
        rig.RunToCompletion();
        Assert.True(double.IsNaN(rig.State.Nbp.Systolic));
    }

    [Fact]
    public void AutoModeMeasuresEveryInterval()
    {
        var rig = new Rig(NbpMode.Auto);
        rig.State.Nbp.IntervalMinutes = 5;
        var starts = new List<double>();
        var wasMeasuring = false;
        rig.Run(16 * 60, dt: 0.5, perFrame: () =>
        {
            if (rig.State.Nbp.Measuring && !wasMeasuring) starts.Add(rig.Elapsed);
            wasMeasuring = rig.State.Nbp.Measuring;
        });

        Assert.Equal(new[] { 300.0, 600.0, 900.0 }, starts);
        Assert.Equal(T0.AddSeconds(900 + NbpCycle.MeasurementSeconds), rig.State.Nbp.LastMeasured);
    }

    [Fact]
    public void ConceptDefaultIsAutoEvery15Minutes()
    {
        var rig = new Rig(new MonitorState().Nbp.Mode);
        rig.Run(899, dt: 0.5);
        Assert.False(rig.State.Nbp.Measuring);
        rig.Run(1, dt: 0.5);
        Assert.True(rig.State.Nbp.Measuring);
    }

    [Fact]
    public void ManualModeNeverMeasuresByItself()
    {
        var rig = new Rig(NbpMode.Manual);
        rig.Run(3600, dt: 1);
        Assert.False(rig.State.Nbp.Measuring);
        Assert.Equal(120, rig.State.Nbp.Systolic);
    }

    [Fact]
    public void SetModeChangesModeAndInterval()
    {
        var rig = new Rig(NbpMode.Manual);
        rig.Cycle.SetMode(rig.State, NbpMode.Auto, 2, rig.Now);
        Assert.Equal(NbpMode.Auto, rig.State.Nbp.Mode);
        Assert.Equal(2, rig.State.Nbp.IntervalMinutes);
        Assert.False(rig.State.Nbp.Measuring);
        rig.Run(120, dt: 0.5);
        Assert.True(rig.State.Nbp.Measuring);

        rig.Cycle.SetMode(rig.State, NbpMode.Manual, null, rig.Now);
        Assert.Equal(2, rig.State.Nbp.IntervalMinutes);
        Assert.Equal(NbpMode.Manual, rig.State.Nbp.Mode);
        Assert.True(rig.State.Nbp.Measuring); // the running measurement completes
    }

    [Fact]
    public void StatRepeatsForFiveMinutesThenRestoresTheMode()
    {
        var rig = new Rig(NbpMode.Auto);
        rig.Cycle.SetMode(rig.State, NbpMode.Stat, null, rig.Now);
        Assert.Equal(NbpMode.Stat, rig.State.Nbp.Mode);
        Assert.True(rig.State.Nbp.Measuring);

        var results = 0;
        var last = rig.State.Nbp.LastMeasured;
        rig.Run(NbpCycle.StatSeriesSeconds + NbpCycle.MeasurementSeconds + 1, dt: 0.5, perFrame: () =>
        {
            if (rig.State.Nbp.LastMeasured != last) results++;
            last = rig.State.Nbp.LastMeasured;
        });

        Assert.Equal(10, results); // 300 s / 30 s per measurement, back to back
        Assert.Equal(NbpMode.Auto, rig.State.Nbp.Mode);
        Assert.False(rig.State.Nbp.Measuring);
    }

    [Fact]
    public void StopDuringStatEndsTheSeries()
    {
        var rig = new Rig(NbpMode.Manual);
        rig.Cycle.SetMode(rig.State, NbpMode.Stat, null, rig.Now);
        rig.Run(40);
        rig.StartStop();
        Assert.False(rig.State.Nbp.Measuring);
        Assert.Equal(NbpMode.Manual, rig.State.Nbp.Mode);
        rig.Run(60);
        Assert.False(rig.State.Nbp.Measuring);
    }

    [Fact]
    public void FollowsMeasuringFlagSetByAController()
    {
        var rig = new Rig();
        rig.State.Nbp.Measuring = true;
        var duration = rig.RunToCompletion();
        Assert.InRange(duration, 25, 35);
        Assert.Equal(rig.Now, rig.State.Nbp.LastMeasured);

        rig.StartStop();
        rig.Run(5);
        rig.State.Nbp.Measuring = false; // controller abort
        rig.Run(0.1);
        Assert.Equal(0, rig.State.Nbp.CuffPressure);
        rig.Run(60);
        Assert.False(rig.State.Nbp.Measuring);
    }

    [Fact]
    public void PausedSimulationFreezesTheMeasurement()
    {
        var rig = new Rig();
        rig.StartStop();
        rig.Run(5);
        var cuff = rig.State.Nbp.CuffPressure;
        rig.State.Settings.Running = false;
        rig.Run(60);
        Assert.True(rig.State.Nbp.Measuring);
        Assert.Equal(cuff, rig.State.Nbp.CuffPressure);
    }

    [Fact]
    public void StandbyAbortsTheMeasurement()
    {
        var rig = new Rig();
        rig.StartStop();
        rig.Run(5);
        rig.State.Settings.Standby = true;
        rig.Run(0.1);
        Assert.False(rig.State.Nbp.Measuring);
        rig.StartStop();
        Assert.False(rig.State.Nbp.Measuring);
    }
}
