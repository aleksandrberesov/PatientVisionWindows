using PatientVision.Core.Alarms;
using PatientVision.Core.Domain;

namespace PatientVision.Core.Tests.Alarms;

public sealed class AlarmEngineTests
{
    [Fact]
    public void OnsetDelayHoldsBackTheAlarm()
    {
        var h = new AlarmHarness(onsetDelay: 3);
        h.State.Ecg.HeartRate = 135;
        h.Run(2.9);
        Assert.Empty(h.Alarms);
        h.Run(0.2);
        Assert.Equal(new[] { "HR_HIGH" }, h.Codes());
    }

    [Fact]
    public void InterruptedConditionRestartsTheOnsetDelay()
    {
        var h = new AlarmHarness(onsetDelay: 3);
        h.State.Ecg.HeartRate = 135;
        h.Run(2);
        h.State.Ecg.HeartRate = 60;
        h.Run(0.1);
        h.State.Ecg.HeartRate = 135;
        h.Run(2);
        Assert.Empty(h.Alarms);
        h.Run(1.1);
        Assert.Equal(new[] { "HR_HIGH" }, h.Codes());
    }

    [Fact]
    public void DefaultOnsetDelayIsAboutThreeSeconds()
    {
        var engine = new AlarmEngine();
        Assert.InRange(engine.OnsetDelaySeconds, 2, 4);
        Assert.Equal(20, engine.ApneaDelaySeconds);
    }

    [Fact]
    public void RedAlarmLatchesUntilAlarmsReset()
    {
        var h = new AlarmHarness();
        h.State.Ecg.Rhythm = EcgRhythm.VentricularTachycardia;
        h.Run(1);
        h.State.Ecg.Rhythm = EcgRhythm.Sinus;
        h.Run(5);

        var latched = Assert.Single(h.Alarms);
        Assert.Equal(AlarmCodes.VTach, latched.Code);
        Assert.False(latched.Acknowledged);
        Assert.Equal(AlarmPriority.High, h.Engine.AudibleTone(h.State));

        h.Reset();
        Assert.Empty(h.Alarms);
        h.Run(1);
        Assert.Empty(h.Alarms);
    }

    [Fact]
    public void YellowAlarmClearsWithoutReset()
    {
        var h = new AlarmHarness();
        h.State.Co2.EtCo2 = 55;
        h.Run();
        Assert.NotEmpty(h.Alarms);
        h.State.Co2.EtCo2 = 38;
        h.Run();
        Assert.Empty(h.Alarms);
    }

    [Fact]
    public void AlarmsResetAcknowledgesActiveAlarmsUntilTheyRecur()
    {
        var h = new AlarmHarness();
        h.State.Ecg.HeartRate = 135;
        h.Run();
        h.Reset();

        var acked = Assert.Single(h.Alarms);
        Assert.True(acked.Acknowledged);
        Assert.Null(h.Engine.AudibleTone(h.State));

        h.State.Ecg.HeartRate = 137; // still the same episode: stays acknowledged
        h.Run();
        Assert.True(h.Find("HR_HIGH")!.Acknowledged);
        Assert.Equal("HR 137 > 120", h.Find("HR_HIGH")!.Text);

        h.State.Ecg.HeartRate = 60;
        h.Run();
        Assert.Empty(h.Alarms);

        h.State.Ecg.HeartRate = 135;
        h.Run();
        Assert.False(Assert.Single(h.Alarms).Acknowledged);
        Assert.Equal(AlarmPriority.Medium, h.Engine.AudibleTone(h.State));
    }

    [Fact]
    public void AcknowledgedRedAlarmDoesNotLatch()
    {
        var h = new AlarmHarness();
        h.State.Ecg.Rhythm = EcgRhythm.Asystole;
        h.Run();
        h.Reset();
        Assert.True(Assert.Single(h.Alarms).Acknowledged);

        h.State.Ecg.Rhythm = EcgRhythm.Sinus;
        h.Run();
        Assert.Empty(h.Alarms);
    }

    [Fact]
    public void LatchedRedAlarmReturningKeepsItsEntry()
    {
        var h = new AlarmHarness();
        h.State.Ecg.Rhythm = EcgRhythm.VentricularFibrillation;
        h.Run();
        var raisedAt = h.Find(AlarmCodes.VFibVTach)!.RaisedAt;
        h.State.Ecg.Rhythm = EcgRhythm.Sinus;
        h.Run(2);
        h.State.Ecg.Rhythm = EcgRhythm.VentricularFibrillation;
        h.Run(2);

        var alarm = Assert.Single(h.Alarms);
        Assert.Equal(raisedAt, alarm.RaisedAt);
        Assert.False(alarm.Acknowledged);
    }

    [Fact]
    public void SupersededRedAlarmIsReplacedNotLatched()
    {
        var h = new AlarmHarness();
        h.State.Ecg.HeartRate = 170;
        h.Run();
        Assert.Equal(new[] { AlarmCodes.ExtremeTachy }, h.Codes());

        h.State.Ecg.Rhythm = EcgRhythm.VentricularTachycardia;
        h.Run();
        Assert.Equal(new[] { AlarmCodes.VTach }, h.Codes());
    }

    [Fact]
    public void ListIsSortedByPriorityThenNewest()
    {
        var h = new AlarmHarness();
        h.State.Spo2.Spo2 = 86;
        h.Run(1);
        h.State.Ecg.LeadsOff = true;
        h.Run(1);
        h.State.Co2.EtCo2 = 55;
        h.Run(1);
        h.State.Temperature.T1 = 40;
        h.Run(1);
        h.State.Spo2.Spo2 = 70; // Desat supersedes "SpO2 86 < 90"
        h.Run(1);

        Assert.Equal(new[] { "DESAT", "T1_HIGH", "ETCO2_HIGH", "LEADS_OFF" }, h.Codes());
    }

    [Fact]
    public void AudioPauseCountsDownToNormal()
    {
        var h = new AlarmHarness();
        h.Engine.ToggleAudioPause(h.State);
        Assert.Equal(AlarmAudioState.Paused, h.State.AlarmAudio);
        Assert.Equal(120, h.State.AlarmPauseRemaining);

        h.Run(60, dt: 0.5);
        Assert.Equal(AlarmAudioState.Paused, h.State.AlarmAudio);
        Assert.Equal(60, h.State.AlarmPauseRemaining, 6);

        h.Run(60.5, dt: 0.5);
        Assert.Equal(AlarmAudioState.Normal, h.State.AlarmAudio);
        Assert.Equal(0, h.State.AlarmPauseRemaining);
    }

    [Fact]
    public void AudioPauseToggles()
    {
        var h = new AlarmHarness();
        h.Engine.ToggleAudioPause(h.State, 60);
        Assert.Equal(AlarmAudioState.Paused, h.State.AlarmAudio);
        Assert.Equal(60, h.State.AlarmPauseRemaining);

        h.Engine.ToggleAudioPause(h.State);
        Assert.Equal(AlarmAudioState.Normal, h.State.AlarmAudio);
        Assert.Equal(0, h.State.AlarmPauseRemaining);

        h.State.AlarmAudio = AlarmAudioState.Off;
        h.Engine.ToggleAudioPause(h.State);
        Assert.Equal(AlarmAudioState.Normal, h.State.AlarmAudio);
    }

    [Fact]
    public void AudioPauseIsFrozenWhileTheSimulationIsStopped()
    {
        var h = new AlarmHarness();
        h.Engine.ToggleAudioPause(h.State);
        h.State.Settings.Running = false;
        h.Run(30);
        Assert.Equal(120, h.State.AlarmPauseRemaining);
    }

    [Fact]
    public void AudibleToneIsTheHighestUnacknowledgedPriority()
    {
        var h = new AlarmHarness();
        Assert.Null(h.Engine.AudibleTone(h.State));

        h.State.Spo2.SensorOff = true;
        h.Run();
        Assert.Equal(AlarmPriority.Inop, h.Engine.AudibleTone(h.State));

        h.State.Ecg.HeartRate = 135;
        h.Run();
        Assert.Equal(AlarmPriority.Medium, h.Engine.AudibleTone(h.State));

        h.State.Ecg.Rhythm = EcgRhythm.VentricularTachycardia;
        h.Run();
        Assert.Equal(AlarmPriority.High, h.Engine.AudibleTone(h.State));

        h.Engine.ToggleAudioPause(h.State);
        Assert.Null(h.Engine.AudibleTone(h.State));
        h.Engine.ToggleAudioPause(h.State);
        h.State.AlarmAudio = AlarmAudioState.Off;
        Assert.Null(h.Engine.AudibleTone(h.State));
        h.State.AlarmAudio = AlarmAudioState.Normal;

        h.Reset();
        Assert.Null(h.Engine.AudibleTone(h.State));

        h.State.Co2.EtCo2 = 55;
        h.Run();
        Assert.Equal(AlarmPriority.Medium, h.Engine.AudibleTone(h.State));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoppedOrStandbyMonitorHasNoAlarms(bool standby)
    {
        var h = new AlarmHarness();
        h.State.Ecg.Rhythm = EcgRhythm.Asystole;
        h.Run();
        Assert.NotEmpty(h.Alarms);

        if (standby) h.State.Settings.Standby = true;
        else h.State.Settings.Running = false;
        h.Run(5);
        Assert.Empty(h.Alarms);

        h.State.Settings.Standby = false;
        h.State.Settings.Running = true;
        h.State.Ecg.Rhythm = EcgRhythm.Sinus;
        h.Run();
        Assert.Empty(h.Alarms); // the latched alarm was dropped, not resumed
    }

    [Fact]
    public void ExternalAlarmIsListedClearedAndLatched()
    {
        var h = new AlarmHarness(onsetDelay: 3);
        var at = AlarmHarness.T0.AddMinutes(1);
        h.Engine.RaiseExternal("SCN_CHECK", "Check patient", AlarmPriority.Medium, "hr", at);
        h.Run();

        var alarm = Assert.Single(h.Alarms);
        Assert.Equal("SCN_CHECK", alarm.Code);
        Assert.Equal("Check patient", alarm.Text);
        Assert.Equal(AlarmPriority.Medium, alarm.Priority);
        Assert.Equal("hr", alarm.Parameter);
        Assert.Equal(at, alarm.RaisedAt);

        h.Engine.ClearExternal("SCN_CHECK");
        h.Run();
        Assert.Empty(h.Alarms);

        h.Engine.RaiseExternal("VTACH_EXT", "VTach", AlarmPriority.High, null, h.Now);
        h.Run();
        h.Engine.ClearExternal("VTACH_EXT");
        h.Run(2);
        Assert.Equal(new[] { "VTACH_EXT" }, h.Codes());
        h.Reset();
        Assert.Empty(h.Alarms);
    }

    [Fact]
    public void ExternalAlarmUpdatesInPlaceAndSurvivesAStop()
    {
        var h = new AlarmHarness();
        h.Engine.RaiseExternal("LEADS", "LEADS OFF", AlarmPriority.Inop, "hr", h.Now);
        h.Run();
        h.Engine.RaiseExternal("LEADS", "ECG LEADS OFF", AlarmPriority.Medium, "hr", h.Now.AddSeconds(5));
        h.Run();
        var alarm = Assert.Single(h.Alarms);
        Assert.Equal("ECG LEADS OFF", alarm.Text);
        Assert.Equal(AlarmPriority.Medium, alarm.Priority);

        h.State.Settings.Running = false;
        h.Run();
        Assert.Empty(h.Alarms);
        h.State.Settings.Running = true;
        h.Run();
        Assert.Equal(new[] { "LEADS" }, h.Codes());
    }

    [Fact]
    public void ClearingAnUnknownExternalAlarmIsHarmless()
    {
        var h = new AlarmHarness();
        h.Engine.ClearExternal("NOPE");
        h.Run();
        Assert.Empty(h.Alarms);
    }

    [Fact]
    public void SteadyStateEvaluationDoesNotAllocate()
    {
        var h = new AlarmHarness();
        h.State.Ecg.HeartRate = 135;
        h.State.Spo2.Spo2 = 75;
        h.State.Temperature.T1 = 39.5;
        h.Engine.RaiseExternal("EXT", "External", AlarmPriority.Medium, null, h.Now);
        h.Run(1);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) h.Engine.Evaluate(h.State, 1 / 60.0, h.Now);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }
}
