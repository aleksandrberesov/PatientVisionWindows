using System.Reflection;
using PatientVision.Core.Alarms;
using PatientVision.Core.Domain;
using PatientVision.Core.Simulation;

namespace PatientVision.Core.Tests.Simulation;

public sealed class SimulationPresetsTests
{
    private static readonly string[] ExpectedIds =
    {
        "normal", "sinus_tachy", "sinus_brady", "afib", "aflutter", "svt", "vtach", "vfib", "torsades",
        "asystole", "avb3", "paced", "hypoxia", "hypotension", "hypertension", "apnea", "cpr",
    };

    public static TheoryData<string> Ids => new(ExpectedIds);

    [Fact]
    public void CatalogListsEveryPresetOnce()
    {
        Assert.Equal(ExpectedIds, SimulationPresets.All.Select(p => p.Id));
        Assert.All(SimulationPresets.All, p =>
        {
            Assert.Equal("preset_" + p.Id, p.NameKey);
            Assert.False(string.IsNullOrWhiteSpace(p.Name));
        });
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void EveryPresetAppliesAndNormalRestoresTheConceptDefaults(string id)
    {
        var fresh = Snapshot(new MonitorState());
        var state = new MonitorState();
        var revision = state.Revision;

        SimulationPresets.Apply(state, id);
        Assert.True(state.Revision > revision);
        Assert.All(Snapshot(state), kv => Assert.False(kv.Value is double d && double.IsNaN(d), kv.Key));

        SimulationPresets.Apply(state, "normal");
        Assert.Equal(fresh, Snapshot(state));
    }

    [Fact]
    public void NormalOnAFreshMonitorChangesNothing()
    {
        var state = new MonitorState();
        SimulationPresets.Apply(state, "normal");
        Assert.Equal(Snapshot(new MonitorState()), Snapshot(state));
    }

    [Fact]
    public void UnknownIdIsRejected()
    {
        var state = new MonitorState();
        Assert.Throws<ArgumentException>(() => SimulationPresets.Apply(state, "nope"));
        Assert.False(SimulationPresets.TryApply(state, ""));
        Assert.Equal(Snapshot(new MonitorState()), Snapshot(state));
    }

    [Fact]
    public void IdsAreCaseInsensitive()
    {
        var state = new MonitorState();
        Assert.True(SimulationPresets.TryApply(state, " VFib "));
        Assert.Equal(EcgRhythm.VentricularFibrillation, state.Ecg.Rhythm);
    }

    [Fact]
    public void PresetsAreCoherent()
    {
        var s = new MonitorState();
        SimulationPresets.Apply(s, "hypertension");
        Assert.Equal(190, s.Abp.Systolic);
        Assert.Equal(137, s.Abp.Mean); // 110 + 80 / 3
        Assert.Equal(7.0, s.CardiacOutput.Cco); // 88 bpm x 80 mL
        Assert.Equal(Math.Round(7.0 / (10.0 / 5.1), 1), s.CardiacOutput.Cci);
        Assert.Equal(Math.Round(80 * (137 - 10) / 7.0), s.CardiacOutput.Svr);

        SimulationPresets.Apply(s, "apnea");
        Assert.Equal(0, s.Ventilation.RespRate);
        Assert.Equal(0, s.Co2.AwRr);
        Assert.Equal(0, s.Ventilation.MvMeasured);
        Assert.Equal(15, s.Ventilation.RrSet); // ventilator settings untouched

        SimulationPresets.Apply(s, "cpr");
        Assert.True(s.Ecg.CprActive);
        Assert.Equal(EcgRhythm.VentricularFibrillation, s.Ecg.Rhythm);
        Assert.Equal(CapnoShape.Irregular, s.Co2.Shape);

        SimulationPresets.Apply(s, "asystole");
        Assert.False(s.Ecg.CprActive);
        Assert.Equal(0, s.Ecg.HeartRate);
        Assert.Equal(0, s.Spo2.PulseRate);
        Assert.Equal(0, s.CardiacOutput.Cco);
    }

    [Fact]
    public void PresetsLeaveLimitsSettingsAndNbpAlone()
    {
        var s = new MonitorState();
        s.Limits.Hr.High = 130;
        s.Settings.AlarmVolume = 9;
        s.Ecg.LeadsOff = true;
        s.Nbp.Systolic = 101;
        SimulationPresets.Apply(s, "svt");
        Assert.Equal(130, s.Limits.Hr.High);
        Assert.Equal(9, s.Settings.AlarmVolume);
        Assert.True(s.Ecg.LeadsOff);
        Assert.Equal(101, s.Nbp.Systolic);
    }

    [Theory]
    [InlineData("normal", null)]
    [InlineData("paced", null)]
    [InlineData("sinus_tachy", "HR_HIGH")]
    [InlineData("sinus_brady", "HR_LOW")]
    [InlineData("afib", "AFIB")]
    [InlineData("aflutter", "EXTREME_TACHY")]
    [InlineData("svt", "EXTREME_TACHY")]
    [InlineData("vtach", "VTACH")]
    [InlineData("vfib", "VFIB_VTACH")]
    [InlineData("torsades", "VFIB_VTACH")]
    [InlineData("asystole", "ASYSTOLE")]
    [InlineData("avb3", "EXTREME_BRADY")]
    [InlineData("hypoxia", "SPO2_LOW")]
    [InlineData("hypotension", "ABP_SYS_LOW")]
    [InlineData("hypertension", "ABP_SYS_HIGH")]
    [InlineData("apnea", "APNEA")]
    [InlineData("cpr", "VFIB_VTACH")]
    public void PresetRaisesTheMatchingAlarm(string id, string? expectedCode)
    {
        var s = new MonitorState();
        SimulationPresets.Apply(s, id);
        var engine = new AlarmEngine { OnsetDelaySeconds = 0, ApneaDelaySeconds = 0 };
        engine.Evaluate(s, 0.1, new DateTime(2026, 10, 17, 12, 0, 0));

        if (expectedCode is null) Assert.Empty(s.Alarms);
        else Assert.Contains(s.Alarms, a => a.Code == expectedCode);
        if (expectedCode is "VTACH" or "VFIB_VTACH" or "ASYSTOLE") Assert.Equal(expectedCode, s.Alarms[0].Code);
    }

    /// <summary>Every public scalar of the model (sub-objects included), except the cache revision.</summary>
    private static SortedDictionary<string, object?> Snapshot(MonitorState s)
    {
        var result = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (var p in typeof(MonitorState).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.Name == nameof(MonitorState.Revision)) continue;
            var value = p.GetValue(s);
            if (IsScalar(p.PropertyType)) result[p.Name] = value;
            else if (value != null && p.PropertyType.Namespace == typeof(MonitorState).Namespace)
            {
                foreach (var q in p.PropertyType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (IsScalar(q.PropertyType)) result[p.Name + "." + q.Name] = q.GetValue(value);
                }
            }
        }
        return result;
    }

    private static bool IsScalar(Type t)
    {
        t = Nullable.GetUnderlyingType(t) ?? t;
        return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(DateTime);
    }
}
