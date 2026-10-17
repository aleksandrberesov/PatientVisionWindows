using PatientVision.Core.Alarms;
using PatientVision.Core.Domain;

namespace PatientVision.Core.Tests.Alarms;

/// <summary>Every fixed-text rule: raised with the right text/priority/parameter, then cleared (red ones latch).</summary>
public sealed class FixedRuleTests
{
    public sealed record Case(
        string Code, string Text, AlarmPriority Priority, string Parameter,
        Action<MonitorState> Raise, Action<MonitorState> End)
    {
        public override string ToString() => $"{Code} ({Text})";
    }

    public static TheoryData<Case> Cases => new()
    {
        new(AlarmCodes.Asystole, "Asystole", AlarmPriority.High, "hr",
            s => { s.Ecg.Rhythm = EcgRhythm.Asystole; s.Ecg.HeartRate = 0; },
            s => { s.Ecg.Rhythm = EcgRhythm.Sinus; s.Ecg.HeartRate = 60; }),
        new(AlarmCodes.VFibVTach, "VFib/VTach", AlarmPriority.High, "hr",
            s => s.Ecg.Rhythm = EcgRhythm.VentricularFibrillation, s => s.Ecg.Rhythm = EcgRhythm.Sinus),
        new(AlarmCodes.VFibVTach, "VFib/VTach", AlarmPriority.High, "hr",
            s => { s.Ecg.Rhythm = EcgRhythm.Torsades; s.Ecg.HeartRate = 250; },
            s => { s.Ecg.Rhythm = EcgRhythm.Sinus; s.Ecg.HeartRate = 60; }),
        new(AlarmCodes.VTach, "VTach", AlarmPriority.High, "hr",
            s => { s.Ecg.Rhythm = EcgRhythm.VentricularTachycardia; s.Ecg.HeartRate = 170; },
            s => { s.Ecg.Rhythm = EcgRhythm.Sinus; s.Ecg.HeartRate = 60; }),
        new(AlarmCodes.ExtremeTachy, "Extreme Tachy", AlarmPriority.High, "hr",
            s => s.Ecg.HeartRate = 175, s => s.Ecg.HeartRate = 60),
        new(AlarmCodes.ExtremeBrady, "Extreme Brady", AlarmPriority.High, "hr",
            s => s.Ecg.HeartRate = 30, s => s.Ecg.HeartRate = 60),
        new(AlarmCodes.Desat, "Desat", AlarmPriority.High, "spo2",
            s => s.Spo2.Spo2 = 72, s => s.Spo2.Spo2 = 98),
        new(AlarmCodes.Apnea, "Apnea", AlarmPriority.High, "co2",
            s => { s.Ventilation.RespRate = 0; s.Co2.AwRr = 0; },
            s => { s.Ventilation.RespRate = 20; s.Co2.AwRr = 20; }),
        new(AlarmCodes.Afib, "Afib", AlarmPriority.Medium, "hr",
            s => s.Ecg.Rhythm = EcgRhythm.AtrialFibrillation, s => s.Ecg.Rhythm = EcgRhythm.Sinus),
        new(AlarmCodes.PvcHigh, "PVCs/min High", AlarmPriority.Medium, "pvc",
            s => s.Ecg.PvcPerMin = 11, s => s.Ecg.PvcPerMin = 3),
        new(AlarmCodes.LeadsOff, "LEADS OFF", AlarmPriority.Inop, "hr",
            s => s.Ecg.LeadsOff = true, s => s.Ecg.LeadsOff = false),
        new(AlarmCodes.Spo2NoSensor, "SpO2 NO SENSOR", AlarmPriority.Inop, "spo2",
            s => s.Spo2.SensorOff = true, s => s.Spo2.SensorOff = false),
        new(AlarmCodes.NbpFailed, "NBP MEASURE FAILED", AlarmPriority.Inop, "nbp",
            s => s.Nbp.Systolic = double.NaN, s => s.Nbp.Systolic = 120),
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void RuleRaisesAndClears(Case c)
    {
        var h = new AlarmHarness(onsetDelay: 0, apneaDelay: 0);
        c.Raise(h.State);
        h.Run(0.5);

        var alarm = h.Find(c.Code);
        Assert.NotNull(alarm);
        Assert.Equal(c.Text, alarm.Text);
        Assert.Equal(c.Priority, alarm.Priority);
        Assert.Equal(c.Parameter, alarm.Parameter);
        Assert.Equal(c.Code, h.Alarms[0].Code); // the most important alarm leads the list

        c.End(h.State);
        h.Run(0.5);
        if (c.Priority == AlarmPriority.High)
        {
            Assert.Equal(new[] { c.Code }, h.Codes()); // latched
            h.Reset();
        }
        Assert.Empty(h.Alarms);
    }
}
