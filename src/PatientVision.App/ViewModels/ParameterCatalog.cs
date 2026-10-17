using PatientVision.Core.Domain;
using PatientVision.Core.Localization;

namespace PatientVision.App.ViewModels;

/// <summary>
/// The monitor's numeric blocks ("hr", "spo2", "abp", ...): display title, the alarm limits that belong to
/// each, and the editors of its simulated values. Shared by the Simulation / Alarms pages of Main Setup and
/// by the per-parameter quick setup, so ranges and steps are defined once (the Android port copies them).
/// </summary>
public static class ParameterCatalog
{
    /// <summary>Parameter keys in screen order.</summary>
    public static readonly IReadOnlyList<string> Keys = new[]
    {
        "hr", "spo2", "abp", "cvp", "pap", "paw", "flow", "co2", "cco", "nbp", "temp", "svo2",
    };

    public static bool IsKnown(string? key) => key is not null && Keys.Contains(key);

    public static string Title(string key) => key switch
    {
        "hr" => Strings.S("setup_param_hr", "ECG / Heart rate"),
        "spo2" => Strings.S("setup_param_spo2", "SpO2 / Pleth"),
        "abp" => Strings.S("setup_param_abp", "Arterial pressure (ABP)"),
        "cvp" => Strings.S("setup_param_cvp", "Central venous pressure (CVP)"),
        "pap" => Strings.S("setup_param_pap", "Pulmonary artery pressure (PAP)"),
        "paw" => Strings.S("setup_param_paw", "Airway pressure (Paw)"),
        "flow" => Strings.S("setup_param_flow", "Ventilation (Flow)"),
        "co2" => Strings.S("setup_param_co2", "CO2 / Capnography"),
        "cco" => Strings.S("setup_param_cco", "Cardiac output (CCO)"),
        "nbp" => Strings.S("setup_param_nbp", "Non-invasive pressure (NBP)"),
        "temp" => Strings.S("setup_param_temp", "Temperature"),
        "svo2" => Strings.S("setup_param_svo2", "Mixed venous saturation (SvO2)"),
        _ => key,
    };

    /// <summary>Ids of <see cref="AlarmLimitCatalog"/> entries shown with the parameter.</summary>
    public static IReadOnlyList<string> LimitIds(string key) => key switch
    {
        "hr" => new[] { "hr", "pvc" },
        "spo2" => new[] { "spo2", "pulse" },
        "abp" => new[] { "abp_sys", "abp_dia", "abp_mean" },
        "cvp" => new[] { "cvp" },
        "pap" => new[] { "pap_sys", "pap_dia", "pap_mean" },
        "paw" => new[] { "pip" },
        "co2" => new[] { "etco2", "awrr", "imco2" },
        "cco" => new[] { "cco" },
        "nbp" => new[] { "nbp_sys", "nbp_dia", "nbp_mean" },
        "temp" => new[] { "t1", "t2" },
        "svo2" => new[] { "svo2" },
        _ => Array.Empty<string>(),
    };

    /// <summary>Limit rows of a parameter, in catalog order.</summary>
    public static IReadOnlyList<SetupItem> LimitFields(string key)
    {
        var ids = LimitIds(key);
        return AlarmLimitCatalog.All.Where(d => ids.Contains(d.Id)).Select(d => (SetupItem)new LimitField(d)).ToArray();
    }

    /// <summary>Editors of the simulated values of a parameter (instructor control).</summary>
    public static IReadOnlyList<SetupItem> ValueFields(string key) => key switch
    {
        "hr" => new SetupItem[]
        {
            Rhythm(),
            Num(Strings.S("setup_sim_hr", "Heart rate"), new(0, 300, 5), Units.Bpm, s => s.Ecg.HeartRate, (s, v) => s.Ecg.HeartRate = v),
            Num(Strings.S("setup_sim_pvc", "PVCs"), new(0, 60, 1), Units.PerMin, s => s.Ecg.PvcPerMin, (s, v) => s.Ecg.PvcPerMin = (int)v),
            Toggle(Strings.S("setup_sim_leads_off", "ECG leads off"), s => s.Ecg.LeadsOff, (s, v) => s.Ecg.LeadsOff = v),
            Toggle(Strings.S("setup_sim_cpr", "CPR in progress"), s => s.Ecg.CprActive, (s, v) => s.Ecg.CprActive = v),
            Num(Strings.S("setup_sim_cpr_rate", "Compression rate"), new(60, 150, 5), Units.PerMin, s => s.Ecg.CprRatePerMin, (s, v) => s.Ecg.CprRatePerMin = v),
        },
        "spo2" => new SetupItem[]
        {
            Num(Strings.S("setup_sim_spo2", "SpO2"), new(0, 100, 1), Units.Percent, s => s.Spo2.Spo2, (s, v) => s.Spo2.Spo2 = v),
            Num(Strings.S("setup_sim_pulse", "Pulse rate"), new(0, 300, 5), Units.Bpm, s => s.Spo2.PulseRate, (s, v) => s.Spo2.PulseRate = v),
            Num(Strings.S("setup_sim_perfusion", "Perfusion index"), new(0, 10, 0.1, 2), string.Empty, s => s.Spo2.PerfusionIndex, (s, v) => s.Spo2.PerfusionIndex = v),
            Toggle(Strings.S("setup_sim_spo2_off", "SpO2 sensor off"), s => s.Spo2.SensorOff, (s, v) => s.Spo2.SensorOff = v),
        },
        "abp" => Pressure(s => s.Abp, new(0, 300, 5)),
        "cvp" => new SetupItem[]
        {
            Num(Strings.S("setup_sim_cvp", "CVP"), new(-10, 60, 0.5, 1), Units.MmHg, s => s.Cvp, (s, v) => s.Cvp = v),
        },
        "pap" => Pressure(s => s.Pap, new(-10, 120, 1)),
        "paw" => new SetupItem[]
        {
            Num(Strings.S("setup_sim_pip", "PIP (peak)"), new(0, 120, 1), Units.CmH2O, s => s.Ventilation.Pip, (s, v) => s.Ventilation.Pip = v),
            Num(Strings.S("setup_sim_pmean", "Pmean"), new(0, 120, 1), Units.CmH2O, s => s.Ventilation.Pmean, (s, v) => s.Ventilation.Pmean = v),
            Num(Strings.S("setup_sim_peep", "PEEP"), new(0, 50, 1), Units.CmH2O, s => s.Ventilation.Peep, (s, v) => s.Ventilation.Peep = v),
        },
        "flow" => new SetupItem[]
        {
            Num(Strings.S("setup_sim_resp_rate", "Breathing rate (waves)"), new(0, 80, 1), Units.BreathsPerMin, s => s.Ventilation.RespRate, (s, v) => s.Ventilation.RespRate = v),
            Num(Strings.S("setup_sim_rr_set", "RR set"), new(0, 80, 1), Units.BreathsPerMin, s => s.Ventilation.RrSet, (s, v) => s.Ventilation.RrSet = v),
            Num(Strings.S("setup_sim_tv_set", "TV set"), new(0, 2000, 10), Units.Ml, s => s.Ventilation.TvSet, (s, v) => s.Ventilation.TvSet = v),
            Num(Strings.S("setup_sim_mv_set", "MV set"), new(0, 50, 0.1, 2), Units.LPerMin, s => s.Ventilation.MvSet, (s, v) => s.Ventilation.MvSet = v),
            Num(Strings.S("setup_sim_rr_meas", "RR measured"), new(0, 80, 1), Units.BreathsPerMin, s => s.Ventilation.RrMeasured, (s, v) => s.Ventilation.RrMeasured = v),
            Num(Strings.S("setup_sim_tv_meas", "TV measured"), new(0, 2000, 10), Units.Ml, s => s.Ventilation.TvMeasured, (s, v) => s.Ventilation.TvMeasured = v),
            Num(Strings.S("setup_sim_mv_meas", "MV measured"), new(0, 50, 0.1, 2), Units.LPerMin, s => s.Ventilation.MvMeasured, (s, v) => s.Ventilation.MvMeasured = v),
        },
        "co2" => new SetupItem[]
        {
            Num(Strings.S("setup_sim_etco2", "etCO2"), new(0, 150, 1), Units.MmHg, s => s.Co2.EtCo2, (s, v) => s.Co2.EtCo2 = v),
            Num(Strings.S("setup_sim_awrr", "awRR"), new(0, 150, 1), Units.BreathsPerMin, s => s.Co2.AwRr, (s, v) => s.Co2.AwRr = v),
            Num(Strings.S("setup_sim_imco2", "imCO2"), new(0, 20, 1), Units.MmHg, s => s.Co2.ImCo2, (s, v) => s.Co2.ImCo2 = v),
            CapnoShapeChoice(),
        },
        "cco" => new SetupItem[]
        {
            Num(Strings.S("setup_sim_cco", "CCO"), new(0, 20, 0.1, 1), Units.LPerMin, s => s.CardiacOutput.Cco, (s, v) => s.CardiacOutput.Cco = v),
            Num(Strings.S("setup_sim_cci", "CCI"), new(0, 10, 0.1, 1), Units.LPerMinM2, s => s.CardiacOutput.Cci, (s, v) => s.CardiacOutput.Cci = v),
            Num(Strings.S("setup_sim_sv", "Stroke volume"), new(0, 250, 1), Units.Ml, s => s.CardiacOutput.Sv, (s, v) => s.CardiacOutput.Sv = v),
            Num(Strings.S("setup_sim_svr", "SVR"), new(0, 5000, 10), Units.Svr, s => s.CardiacOutput.Svr, (s, v) => s.CardiacOutput.Svr = v),
        },
        "nbp" => new SetupItem[]
        {
            Num(Strings.S("setup_sim_sys", "Systolic"), new(0, 300, 5), Units.MmHg, s => s.Nbp.Systolic, (s, v) => s.Nbp.Systolic = v),
            Num(Strings.S("setup_sim_dia", "Diastolic"), new(0, 300, 5), Units.MmHg, s => s.Nbp.Diastolic, (s, v) => s.Nbp.Diastolic = v),
            Mean(new(0, 300, 5), s => s.Nbp.Mean, (s, v) => s.Nbp.Mean = v),
        },
        "temp" => new SetupItem[]
        {
            Num(Strings.S("setup_sim_t1", "T1"), new(25, 45, 0.1, 1), Units.Celsius, s => s.Temperature.T1, (s, v) => s.Temperature.T1 = v),
            Num(Strings.S("setup_sim_t2", "T2"), new(25, 45, 0.1, 1), Units.Celsius, s => s.Temperature.T2, (s, v) => s.Temperature.T2 = v),
        },
        "svo2" => new SetupItem[]
        {
            Num(Strings.S("setup_sim_svo2", "SvO2"), new(0, 100, 1), Units.Percent, s => s.Svo2, (s, v) => s.Svo2 = v),
        },
        _ => Array.Empty<SetupItem>(),
    };

    /// <summary>Localized name of a rhythm.</summary>
    public static string RhythmName(EcgRhythm rhythm) => rhythm switch
    {
        EcgRhythm.Sinus => Strings.S("setup_rhythm_sinus", "Sinus rhythm"),
        EcgRhythm.AtrialFibrillation => Strings.S("setup_rhythm_afib", "Atrial fibrillation"),
        EcgRhythm.AtrialFlutter => Strings.S("setup_rhythm_aflutter", "Atrial flutter"),
        EcgRhythm.Svt => Strings.S("setup_rhythm_svt", "Supraventricular tachycardia"),
        EcgRhythm.VentricularTachycardia => Strings.S("setup_rhythm_vtach", "Ventricular tachycardia"),
        EcgRhythm.VentricularFibrillation => Strings.S("setup_rhythm_vfib", "Ventricular fibrillation"),
        EcgRhythm.Torsades => Strings.S("setup_rhythm_torsades", "Torsades de pointes"),
        EcgRhythm.Asystole => Strings.S("setup_rhythm_asystole", "Asystole"),
        EcgRhythm.CompleteAvBlock => Strings.S("setup_rhythm_avb3", "Complete AV block"),
        EcgRhythm.Paced => Strings.S("setup_rhythm_paced", "Paced rhythm"),
        EcgRhythm.Recorded => Strings.S("setup_rhythm_recorded", "Recorded rhythm (from controller)"),
        _ => rhythm.ToString(),
    };

    private static ChoiceField Rhythm()
    {
        var options = Enum.GetValues<EcgRhythm>().Select(r => new ChoiceOption(RhythmName(r), r)).ToArray();
        return new ChoiceField(Strings.S("setup_sim_rhythm", "Rhythm"), options,
            c => c.State.Ecg.Rhythm, (c, v) => { if (v is EcgRhythm r) c.State.Ecg.Rhythm = r; })
        {
            Change = SetupChange.Structural,
        };
    }

    private static ChoiceField CapnoShapeChoice()
    {
        var options = new[]
        {
            new ChoiceOption(Strings.S("setup_capno_normal", "Normal"), CapnoShape.Normal),
            new ChoiceOption(Strings.S("setup_capno_shark_fin", "Shark fin (bronchospasm)"), CapnoShape.SharkFin),
            new ChoiceOption(Strings.S("setup_capno_irregular", "Irregular"), CapnoShape.Irregular),
        };
        return new ChoiceField(Strings.S("setup_sim_capno_shape", "Capnogram shape"), options,
            c => c.State.Co2.Shape, (c, v) => { if (v is CapnoShape s) c.State.Co2.Shape = s; });
    }

    private static SetupItem[] Pressure(Func<MonitorState, PressureState> p, NumberSpec spec) => new SetupItem[]
    {
        Num(Strings.S("setup_sim_sys", "Systolic"), spec, Units.MmHg, s => p(s).Systolic, (s, v) => p(s).Systolic = v),
        Num(Strings.S("setup_sim_dia", "Diastolic"), spec, Units.MmHg, s => p(s).Diastolic, (s, v) => p(s).Diastolic = v),
        Mean(spec, s => p(s).Mean, (s, v) => p(s).Mean = v),
    };

    private static NumberField Mean(NumberSpec spec, Func<MonitorState, double?> get, Action<MonitorState, double?> set) =>
        new(Strings.S("setup_sim_mean", "Mean"), spec, Units.MmHg, c => get(c.State), (c, v) => set(c.State, v))
        {
            AllowEmpty = true,
            EmptyText = Strings.S("setup_auto", "auto"),
            Hint = Strings.S("setup_mean_hint", "Leave empty to compute from systolic and diastolic"),
        };

    internal static NumberField Num(string label, NumberSpec spec, string unit,
        Func<MonitorState, double> get, Action<MonitorState, double> set, SetupChange change = SetupChange.None) =>
        new(label, spec, unit, c => get(c.State), (c, v) => { if (v is { } d) set(c.State, d); }) { Change = change };

    internal static ToggleField Toggle(string label, Func<MonitorState, bool> get, Action<MonitorState, bool> set) =>
        new(label, c => get(c.State), (c, v) => set(c.State, v));
}
