using PatientVision.Core.Localization;

namespace PatientVision.App.ViewModels;

/// <summary>
/// Every adjustable alarm limit with its id (prefs key part), range and step. The Android port copies
/// this table. <see cref="All"/> builds fresh entries so labels follow the current UI language.
/// </summary>
public static class AlarmLimitCatalog
{
    public static IReadOnlyList<AlarmLimitDef> All => new AlarmLimitDef[]
    {
        new("hr", Strings.S("setup_lim_hr", "HR"), Units.Bpm, l => l.Hr, 15, 300, 5),
        new("pvc", Strings.S("setup_lim_pvc", "PVC"), Units.PerMin, l => l.Pvc, 0, 99, 1),
        new("spo2", Strings.S("setup_lim_spo2", "SpO2"), Units.Percent, l => l.Spo2, 50, 100, 1),
        new("pulse", Strings.S("setup_lim_pulse", "Pulse"), Units.Bpm, l => l.Pulse, 15, 300, 5),
        new("abp_sys", Strings.S("setup_lim_abp_sys", "ABP systolic"), Units.MmHg, l => l.AbpSys, 10, 300, 5),
        new("abp_dia", Strings.S("setup_lim_abp_dia", "ABP diastolic"), Units.MmHg, l => l.AbpDia, 10, 300, 5),
        new("abp_mean", Strings.S("setup_lim_abp_mean", "ABP mean"), Units.MmHg, l => l.AbpMean, 10, 300, 5),
        new("cvp", Strings.S("setup_lim_cvp", "CVP"), Units.MmHg, l => l.Cvp, -10, 60, 1),
        new("pap_sys", Strings.S("setup_lim_pap_sys", "PAP systolic"), Units.MmHg, l => l.PapSys, -10, 120, 1),
        new("pap_dia", Strings.S("setup_lim_pap_dia", "PAP diastolic"), Units.MmHg, l => l.PapDia, -10, 120, 1),
        new("pap_mean", Strings.S("setup_lim_pap_mean", "PAP mean"), Units.MmHg, l => l.PapMean, -10, 120, 1),
        new("pip", Strings.S("setup_lim_pip", "PIP"), Units.CmH2O, l => l.Pip, 0, 120, 1),
        new("etco2", Strings.S("setup_lim_etco2", "etCO2"), Units.MmHg, l => l.EtCo2, 0, 150, 1),
        new("awrr", Strings.S("setup_lim_awrr", "awRR"), Units.BreathsPerMin, l => l.AwRr, 0, 150, 1),
        new("imco2", Strings.S("setup_lim_imco2", "imCO2"), Units.MmHg, l => l.ImCo2, 0, 20, 1),
        new("cco", Strings.S("setup_lim_cco", "CCO"), Units.LPerMin, l => l.Cco, 0, 20, 0.1, 1),
        new("nbp_sys", Strings.S("setup_lim_nbp_sys", "NBP systolic"), Units.MmHg, l => l.NbpSys, 10, 300, 5),
        new("nbp_dia", Strings.S("setup_lim_nbp_dia", "NBP diastolic"), Units.MmHg, l => l.NbpDia, 10, 300, 5),
        new("nbp_mean", Strings.S("setup_lim_nbp_mean", "NBP mean"), Units.MmHg, l => l.NbpMean, 10, 300, 5),
        new("t1", Strings.S("setup_lim_t1", "T1"), Units.Celsius, l => l.T1, 25, 45, 0.1, 1),
        new("t2", Strings.S("setup_lim_t2", "T2"), Units.Celsius, l => l.T2, 25, 45, 0.1, 1),
        new("svo2", Strings.S("setup_lim_svo2", "SvO2"), Units.Percent, l => l.Svo2, 0, 100, 1),
    };
}
