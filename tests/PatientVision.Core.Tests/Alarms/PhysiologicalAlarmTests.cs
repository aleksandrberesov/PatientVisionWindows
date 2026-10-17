using PatientVision.Core.Alarms;
using PatientVision.Core.Domain;

namespace PatientVision.Core.Tests.Alarms;

public sealed class PhysiologicalAlarmTests
{
    [Fact]
    public void AsystoleIsRedAndSupersedesHrAlarms()
    {
        var h = new AlarmHarness();
        h.State.Ecg.Rhythm = EcgRhythm.Asystole;
        h.State.Ecg.HeartRate = 0;
        h.Run(1);

        var alarm = Assert.Single(h.Alarms);
        Assert.Equal(AlarmCodes.Asystole, alarm.Code);
        Assert.Equal("Asystole", alarm.Text);
        Assert.Equal(AlarmPriority.High, alarm.Priority);
        Assert.Equal("hr", alarm.Parameter);
    }

    [Theory]
    [InlineData(EcgRhythm.VentricularFibrillation)]
    [InlineData(EcgRhythm.Torsades)]
    public void VfAndTorsadesRaiseVFibVTach(EcgRhythm rhythm)
    {
        var h = new AlarmHarness();
        h.State.Ecg.Rhythm = rhythm;
        h.State.Ecg.HeartRate = 250;
        h.Run(1);

        var alarm = Assert.Single(h.Alarms);
        Assert.Equal(AlarmCodes.VFibVTach, alarm.Code);
        Assert.Equal("VFib/VTach", alarm.Text);
        Assert.Equal(AlarmPriority.High, alarm.Priority);
        Assert.Equal("hr", alarm.Parameter);
    }

    [Fact]
    public void VtSupersedesExtremeTachyAndHrHigh()
    {
        var h = new AlarmHarness();
        h.State.Ecg.Rhythm = EcgRhythm.VentricularTachycardia;
        h.State.Ecg.HeartRate = 170;
        h.Run(1);

        var alarm = Assert.Single(h.Alarms);
        Assert.Equal(AlarmCodes.VTach, alarm.Code);
        Assert.Equal("VTach", alarm.Text);
        Assert.Equal(AlarmPriority.High, alarm.Priority);
    }

    [Fact]
    public void ExtremeTachyAboveHighLimitPlus20()
    {
        var h = new AlarmHarness();
        h.State.Ecg.HeartRate = 140;
        h.Run();
        Assert.Equal(new[] { "HR_HIGH" }, h.Codes());

        h.State.Ecg.HeartRate = 145;
        h.Run();
        var alarm = Assert.Single(h.Alarms);
        Assert.Equal(AlarmCodes.ExtremeTachy, alarm.Code);
        Assert.Equal("Extreme Tachy", alarm.Text);
        Assert.Equal(AlarmPriority.High, alarm.Priority);
        Assert.Equal("hr", alarm.Parameter);
    }

    [Fact]
    public void ExtremeTachyIsClampedAt160ForAdults()
    {
        var h = new AlarmHarness();
        h.State.Limits.Hr.High = 150;
        h.State.Ecg.HeartRate = 158;
        h.Run();
        Assert.Equal(new[] { "HR_HIGH" }, h.Codes());

        h.State.Ecg.HeartRate = 161;
        h.Run();
        Assert.Equal(AlarmCodes.ExtremeTachy, Assert.Single(h.Alarms).Code);
    }

    [Fact]
    public void ExtremeBradyBelowLowLimitMinus10()
    {
        var h = new AlarmHarness();
        h.State.Ecg.HeartRate = 40;
        h.Run();
        Assert.Equal(new[] { "HR_LOW" }, h.Codes());

        h.State.Ecg.HeartRate = 35;
        h.Run();
        var alarm = Assert.Single(h.Alarms);
        Assert.Equal(AlarmCodes.ExtremeBrady, alarm.Code);
        Assert.Equal("Extreme Brady", alarm.Text);
        Assert.Equal(AlarmPriority.High, alarm.Priority);
    }

    [Fact]
    public void DesatSupersedesSpo2Low()
    {
        var h = new AlarmHarness();
        h.State.Spo2.Spo2 = 80;
        h.Run();
        Assert.Equal(new[] { "SPO2_LOW" }, h.Codes());

        h.State.Spo2.Spo2 = 75;
        h.Run();
        var alarm = Assert.Single(h.Alarms);
        Assert.Equal(AlarmCodes.Desat, alarm.Code);
        Assert.Equal("Desat", alarm.Text);
        Assert.Equal(AlarmPriority.High, alarm.Priority);
        Assert.Equal("spo2", alarm.Parameter);
    }

    [Fact]
    public void ApneaAfter20SecondsWithoutBreaths()
    {
        var h = new AlarmHarness();
        h.State.Ventilation.RespRate = 0;
        h.State.Co2.AwRr = 0;
        h.Run(19.5);
        Assert.Null(h.Find(AlarmCodes.Apnea));
        Assert.NotNull(h.Find("AWRR_LOW"));

        h.Run(1);
        var apnea = h.Find(AlarmCodes.Apnea);
        Assert.NotNull(apnea);
        Assert.Equal("Apnea", apnea.Text);
        Assert.Equal(AlarmPriority.High, apnea.Priority);
        Assert.Equal("co2", apnea.Parameter);
        Assert.Null(h.Find("AWRR_LOW")); // superseded by Apnea
    }

    [Fact]
    public void BreathingFromEitherSourcePreventsApnea()
    {
        var h = new AlarmHarness(apneaDelay: 0);
        h.State.Ventilation.RespRate = 0;
        h.Run(1);
        Assert.Null(h.Find(AlarmCodes.Apnea));
    }

    [Fact]
    public void AfibIsYellow()
    {
        var h = new AlarmHarness();
        h.State.Ecg.Rhythm = EcgRhythm.AtrialFibrillation;
        h.Run();

        var alarm = Assert.Single(h.Alarms);
        Assert.Equal(AlarmCodes.Afib, alarm.Code);
        Assert.Equal("Afib", alarm.Text);
        Assert.Equal(AlarmPriority.Medium, alarm.Priority);
        Assert.Equal("hr", alarm.Parameter);

        h.State.Ecg.Rhythm = EcgRhythm.Sinus;
        h.Run();
        Assert.Empty(h.Alarms);
    }

    [Fact]
    public void PvcAlarmIsSupersededByLethalArrhythmia()
    {
        var h = new AlarmHarness();
        h.State.Ecg.PvcPerMin = 15;
        h.State.Ecg.Rhythm = EcgRhythm.VentricularTachycardia;
        h.Run();
        Assert.Equal(new[] { AlarmCodes.VTach }, h.Codes());
    }

    [Fact]
    public void LeadsOffIsAnInopAndSilencesEcgAlarms()
    {
        var h = new AlarmHarness();
        h.State.Ecg.LeadsOff = true;
        h.State.Ecg.HeartRate = 135;
        h.State.Ecg.Rhythm = EcgRhythm.VentricularTachycardia;
        h.Run();

        var alarm = Assert.Single(h.Alarms);
        Assert.Equal(AlarmCodes.LeadsOff, alarm.Code);
        Assert.Equal("LEADS OFF", alarm.Text);
        Assert.Equal(AlarmPriority.Inop, alarm.Priority);
        Assert.Equal("hr", alarm.Parameter);

        h.State.Ecg.LeadsOff = false;
        h.State.Ecg.Rhythm = EcgRhythm.Sinus;
        h.State.Ecg.HeartRate = 60;
        h.Run();
        Assert.Empty(h.Alarms);
    }

    [Fact]
    public void Spo2SensorOffIsAnInopAndSilencesSpo2Alarms()
    {
        var h = new AlarmHarness();
        h.State.Spo2.SensorOff = true;
        h.State.Spo2.Spo2 = 70;
        h.Run();

        var alarm = Assert.Single(h.Alarms);
        Assert.Equal(AlarmCodes.Spo2NoSensor, alarm.Code);
        Assert.Equal("SpO2 NO SENSOR", alarm.Text);
        Assert.Equal(AlarmPriority.Inop, alarm.Priority);
        Assert.Equal("spo2", alarm.Parameter);
    }
}
