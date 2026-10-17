using PatientVision.Core.Alarms;
using PatientVision.Core.Domain;

namespace PatientVision.Core.Tests.Alarms;

public sealed class LimitAlarmTests
{
    /// <summary>One limit rule: how to violate it, the expected alarm, how to restore it, which limit it uses.</summary>
    public sealed record Case(
        string Code, string Text, string Parameter,
        Action<MonitorState> Violate, Action<MonitorState> Restore, Func<AlarmLimits, AlarmLimit> Limit)
    {
        public override string ToString() => Code;
    }

    public static TheoryData<Case> Cases => new()
    {
        new("HR_HIGH", "HR 135 > 120", "hr", s => s.Ecg.HeartRate = 135, s => s.Ecg.HeartRate = 60, l => l.Hr),
        new("HR_LOW", "HR 45 < 50", "hr", s => s.Ecg.HeartRate = 45, s => s.Ecg.HeartRate = 60, l => l.Hr),
        new("SPO2_LOW", "SpO2 86 < 90", "spo2", s => s.Spo2.Spo2 = 86, s => s.Spo2.Spo2 = 98, l => l.Spo2),
        new("ABP_SYS_HIGH", "ABPs 170 > 160", "abp", s => s.Abp.Systolic = 170, s => s.Abp.Systolic = 120, l => l.AbpSys),
        new("ABP_SYS_LOW", "ABPs 85 < 90", "abp", s => s.Abp.Systolic = 85, s => s.Abp.Systolic = 120, l => l.AbpSys),
        new("ABP_DIA_LOW", "ABPd 45 < 50", "abp", s => s.Abp.Diastolic = 45, s => s.Abp.Diastolic = 80, l => l.AbpDia),
        new("ABP_MEAN_HIGH", "ABPm 120 > 110", "abp", s => s.Abp.Mean = 120, s => s.Abp.Mean = 85, l => l.AbpMean),
        new("CVP_HIGH", "CVP 15.5 > 12.0", "cvp", s => s.Cvp = 15.5, s => s.Cvp = 8.5, l => l.Cvp),
        new("PAP_SYS_HIGH", "PAPs 40 > 35", "pap", s => s.Pap.Systolic = 40, s => s.Pap.Systolic = 25, l => l.PapSys),
        new("PAP_DIA_LOW", "PAPd 2 < 4", "pap", s => s.Pap.Diastolic = 2, s => s.Pap.Diastolic = 9, l => l.PapDia),
        new("PAP_MEAN_HIGH", "PAPm 25 > 20", "pap", s => s.Pap.Mean = 25, s => s.Pap.Mean = 14, l => l.PapMean),
        new("PIP_HIGH", "PIP 45 > 40", "paw", s => s.Ventilation.Pip = 45, s => s.Ventilation.Pip = 20, l => l.Pip),
        new("ETCO2_HIGH", "etCO2 55 > 50", "co2", s => s.Co2.EtCo2 = 55, s => s.Co2.EtCo2 = 38, l => l.EtCo2),
        new("ETCO2_LOW", "etCO2 25 < 30", "co2", s => s.Co2.EtCo2 = 25, s => s.Co2.EtCo2 = 38, l => l.EtCo2),
        new("AWRR_HIGH", "awRR 35 > 30", "co2", s => s.Co2.AwRr = 35, s => s.Co2.AwRr = 20, l => l.AwRr),
        new("AWRR_LOW", "awRR 5 < 8", "co2", s => s.Co2.AwRr = 5, s => s.Co2.AwRr = 20, l => l.AwRr),
        new("IMCO2_HIGH", "imCO2 6 > 4", "co2", s => s.Co2.ImCo2 = 6, s => s.Co2.ImCo2 = 2, l => l.ImCo2),
        new("CCO_LOW", "CCO 1.5 < 2.0", "cco", s => s.CardiacOutput.Cco = 1.5, s => s.CardiacOutput.Cco = 10, l => l.Cco),
        new("NBP_SYS_HIGH", "NBPs 170 > 160", "nbp", s => s.Nbp.Systolic = 170, s => s.Nbp.Systolic = 120, l => l.NbpSys),
        new("NBP_DIA_LOW", "NBPd 40 < 50", "nbp", s => s.Nbp.Diastolic = 40, s => s.Nbp.Diastolic = 80, l => l.NbpDia),
        new("NBP_MEAN_HIGH", "NBPm 120 > 110", "nbp", s => s.Nbp.Mean = 120, s => s.Nbp.Mean = 94, l => l.NbpMean),
        new("T1_HIGH", "T1 39.5 > 39.0", "temp", s => s.Temperature.T1 = 39.5, s => s.Temperature.T1 = 37.2, l => l.T1),
        new("T2_LOW", "T2 35.5 < 36.0", "temp", s => s.Temperature.T2 = 35.5, s => s.Temperature.T2 = 37.4, l => l.T2),
        new("SVO2_LOW", "SvO2 55 < 60", "svo2", s => s.Svo2 = 55, s => s.Svo2 = 80, l => l.Svo2),
        new("PVC_HIGH", "PVCs/min High", "pvc", s => s.Ecg.PvcPerMin = 12, s => s.Ecg.PvcPerMin = 3, l => l.Pvc),
    };

    [Fact]
    public void ConceptDefaultsRaiseNoAlarm()
    {
        var h = new AlarmHarness(onsetDelay: 3).Run(30);
        Assert.Empty(h.Alarms);
        Assert.Null(h.Engine.AudibleTone(h.State));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void LimitViolationRaisesYellowAlarmAndClearsByItself(Case c)
    {
        var h = new AlarmHarness();
        c.Violate(h.State);
        h.Run(1);

        var alarm = Assert.Single(h.Alarms);
        Assert.Equal(c.Code, alarm.Code);
        Assert.Equal(c.Text, alarm.Text);
        Assert.Equal(c.Parameter, alarm.Parameter);
        Assert.Equal(AlarmPriority.Medium, alarm.Priority);
        Assert.False(alarm.Acknowledged);

        c.Restore(h.State);
        h.Run(0.1);
        Assert.Empty(h.Alarms);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void DisabledLimitRaisesNothing(Case c)
    {
        var h = new AlarmHarness();
        c.Limit(h.State.Limits).Enabled = false;
        c.Violate(h.State);
        h.Run(1);
        Assert.Null(h.Find(c.Code));
    }

    [Fact]
    public void TextFollowsTheShownValue()
    {
        var h = new AlarmHarness();
        h.State.Ecg.HeartRate = 135;
        h.Run();
        h.State.Ecg.HeartRate = 138.4;
        h.Run();
        Assert.Equal("HR 138 > 120", h.Find("HR_HIGH")!.Text);
    }

    [Fact]
    public void ComparesTheDisplayedValue()
    {
        var h = new AlarmHarness();
        h.State.Ecg.HeartRate = 120.4; // shows "120"
        h.Run();
        Assert.Empty(h.Alarms);
        h.State.Ecg.HeartRate = 120.5; // shows "121"
        h.Run();
        Assert.Equal("HR 121 > 120", h.Find("HR_HIGH")!.Text);
    }

    [Fact]
    public void TemperatureTextUsesTheModelLabel()
    {
        var h = new AlarmHarness();
        h.State.Temperature.T1Label = "Tcore";
        h.State.Temperature.T1 = 39.6;
        h.Run();
        Assert.Equal("Tcore 39.6 > 39.0", h.Find("T1_HIGH")!.Text);
    }

    [Fact]
    public void PulseAlarmsOnlyWhileEcgIsUnavailable()
    {
        var h = new AlarmHarness();
        h.State.Spo2.PulseRate = 130;
        h.Run();
        Assert.Null(h.Find("PULSE_HIGH"));

        h.State.Ecg.LeadsOff = true;
        h.Run();
        var pulse = h.Find("PULSE_HIGH");
        Assert.NotNull(pulse);
        Assert.Equal("Pulse 130 > 120", pulse.Text);
        Assert.Equal("pulse", pulse.Parameter);
        Assert.Equal(AlarmPriority.Medium, pulse.Priority);

        h.State.Spo2.PulseRate = 40;
        h.Run();
        Assert.Null(h.Find("PULSE_HIGH"));
        Assert.Equal("Pulse 40 < 50", h.Find("PULSE_LOW")!.Text);
    }

    [Fact]
    public void NbpAlarmsOnlyFromACompletedMeasurement()
    {
        var h = new AlarmHarness(onsetDelay: 3);
        h.State.Nbp.Systolic = 170;
        h.State.Nbp.Measuring = true;
        h.Run(10);
        Assert.Null(h.Find("NBP_SYS_HIGH"));

        h.State.Nbp.Measuring = false;
        h.Run(); // no onset delay for a discrete result
        Assert.NotNull(h.Find("NBP_SYS_HIGH"));

        h.State.Nbp.LastMeasured = null;
        h.Run();
        Assert.Null(h.Find("NBP_SYS_HIGH"));
    }

    [Fact]
    public void FailedNbpMeasurementIsAnInop()
    {
        var h = new AlarmHarness();
        h.State.Nbp.Systolic = double.NaN;
        h.State.Nbp.Diastolic = double.NaN;
        h.State.Nbp.Mean = double.NaN;
        h.Run();

        var inop = Assert.Single(h.Alarms);
        Assert.Equal(AlarmCodes.NbpFailed, inop.Code);
        Assert.Equal("NBP MEASURE FAILED", inop.Text);
        Assert.Equal(AlarmPriority.Inop, inop.Priority);
        Assert.Equal("nbp", inop.Parameter);
    }

    [Fact]
    public void UnzeroedTransducerRaisesNoPressureAlarm()
    {
        var h = new AlarmHarness();
        h.State.Abp.Systolic = 190;
        h.State.Abp.Zeroed = false;
        h.Run();
        Assert.Null(h.Find("ABP_SYS_HIGH"));
    }
}
