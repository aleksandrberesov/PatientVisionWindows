using PatientVision.Core.Domain;

namespace PatientVision.Core.Simulation;

/// <summary>
/// Clinical presets for the adult ICU patient of the concept (intubated, ventilated, arterial and PA lines).
/// Applying one first restores every physiological field to the concept default and then writes the
/// preset's coherent vitals: HR/rhythm/PVCs, SpO2/pulse/perfusion, ABP, CVP, PAP, respiration and CO2,
/// temperatures, SvO2 and cardiac output (CCO = rate × SV, CCI = CCO / BSA, SVR = 80 (MAP − CVP) / CCO).
/// "normal" is exactly the concept screen. Presets describe the patient only: alarm limits, settings,
/// patient data, ECG leads/sensors and the NBP result (it updates at the next measurement) are untouched.
/// The table below is the reference the Android port copies.
/// </summary>
public static class SimulationPresets
{
    /// <summary>Concept defaults; private and never mutated.</summary>
    private static readonly MonitorState Defaults = new();

    // Columns: HR, rhythm, PVC/min, SpO2, pulse, perfusion index, ABP sys/dia, CVP, PAP sys/dia,
    //          resp rate, etCO2, SvO2, stroke volume (mL); then optional temperatures, capnogram shape, CPR.
    private static readonly Entry[] Table =
    {
        new("normal", "Normal sinus rhythm", null),
        new("sinus_tachy", "Sinus tachycardia",
            new(125, EcgRhythm.Sinus, 2, 96, 125, 0.8, 135, 85, 6, 28, 12, 24, 34, 70, 70, T1: 38.4, T2: 38.7)),
        new("sinus_brady", "Sinus bradycardia",
            new(45, EcgRhythm.Sinus, 0, 97, 45, 0.9, 105, 65, 9, 24, 10, 16, 40, 68, 95, T1: 36.6, T2: 36.8)),
        new("afib", "Atrial fibrillation",
            new(115, EcgRhythm.AtrialFibrillation, 4, 95, 104, 0.7, 112, 72, 10, 32, 16, 20, 36, 66, 55)),
        new("aflutter", "Atrial flutter",
            new(150, EcgRhythm.AtrialFlutter, 0, 96, 150, 0.6, 108, 72, 9, 30, 14, 20, 35, 64, 42)),
        new("svt", "Supraventricular tachycardia",
            new(180, EcgRhythm.Svt, 0, 96, 180, 0.5, 98, 68, 10, 30, 15, 24, 32, 62, 32)),
        new("vtach", "Ventricular tachycardia",
            new(170, EcgRhythm.VentricularTachycardia, 0, 91, 170, 0.3, 82, 52, 14, 34, 18, 26, 30, 52, 22)),
        new("vfib", "Ventricular fibrillation",
            new(0, EcgRhythm.VentricularFibrillation, 0, 65, 0, 0.02, 16, 12, 12, 16, 12, 20, 8, 35, 0)),
        new("torsades", "Torsades de pointes",
            new(250, EcgRhythm.Torsades, 0, 70, 0, 0.05, 22, 14, 13, 20, 13, 20, 12, 38, 0)),
        new("asystole", "Asystole",
            new(0, EcgRhythm.Asystole, 0, 62, 0, 0.02, 12, 10, 11, 13, 10, 20, 6, 30, 0)),
        new("avb3", "Complete AV block",
            new(35, EcgRhythm.CompleteAvBlock, 0, 94, 35, 0.6, 92, 50, 12, 30, 14, 18, 38, 55, 95)),
        new("paced", "Paced rhythm",
            new(70, EcgRhythm.Paced, 0, 97, 70, 1.0, 118, 72, 8, 25, 10, 20, 38, 75, 80)),
        new("hypoxia", "Hypoxia",
            new(112, EcgRhythm.Sinus, 3, 84, 112, 0.6, 140, 88, 9, 40, 20, 32, 32, 52, 70)),
        new("hypotension", "Hypotension",
            new(118, EcgRhythm.Sinus, 2, 94, 118, 0.4, 78, 42, 3, 20, 8, 26, 31, 72, 55, T1: 38.6, T2: 38.9)),
        new("hypertension", "Hypertension",
            new(88, EcgRhythm.Sinus, 1, 97, 88, 1.2, 190, 110, 10, 30, 14, 18, 37, 74, 80)),
        new("apnea", "Apnea",
            new(98, EcgRhythm.Sinus, 3, 88, 98, 0.8, 145, 90, 9, 30, 14, 0, 0, 65, 75)),
        new("cpr", "Cardiac arrest, CPR",
            new(0, EcgRhythm.VentricularFibrillation, 0, 78, 110, 0.15, 72, 24, 15, 30, 15, 10, 16, 40, 14,
                Shape: CapnoShape.Irregular, Cpr: true)),
    };

    /// <summary>Every preset, in menu order.</summary>
    public static IReadOnlyList<SimulationPreset> All { get; } = Array.ConvertAll(Table, e => e.Preset);

    /// <summary>Apply a preset by id (case-insensitive). Throws <see cref="ArgumentException"/> for an unknown id.</summary>
    public static void Apply(MonitorState s, string id)
    {
        if (!TryApply(s, id)) throw new ArgumentException($"Unknown simulation preset '{id}'.", nameof(id));
    }

    /// <summary>Apply a preset by id (case-insensitive); false for an unknown id (nothing changes).</summary>
    public static bool TryApply(MonitorState s, string id)
    {
        ArgumentNullException.ThrowIfNull(s);
        var entry = Find(id);
        if (entry is null) return false;
        RestoreDefaults(s);
        if (entry.Vitals is { } v) Write(s, v);
        s.Revision++;
        return true;
    }

    private static Entry? Find(string? id)
    {
        var key = id?.Trim();
        if (string.IsNullOrEmpty(key)) return null;
        foreach (var e in Table)
        {
            if (string.Equals(e.Preset.Id, key, StringComparison.OrdinalIgnoreCase)) return e;
        }
        return null;
    }

    private static void RestoreDefaults(MonitorState s)
    {
        var d = Defaults;
        var ecg = s.Ecg;
        ecg.HeartRate = d.Ecg.HeartRate;
        ecg.Rhythm = d.Ecg.Rhythm;
        ecg.PvcPerMin = d.Ecg.PvcPerMin;
        ecg.RecordedPathology = d.Ecg.RecordedPathology;
        ecg.RecordedName = d.Ecg.RecordedName;
        ecg.CprActive = d.Ecg.CprActive;
        ecg.CprRatePerMin = d.Ecg.CprRatePerMin;

        s.Spo2.Spo2 = d.Spo2.Spo2;
        s.Spo2.PulseRate = d.Spo2.PulseRate;
        s.Spo2.PerfusionIndex = d.Spo2.PerfusionIndex;

        CopyPressure(d.Abp, s.Abp);
        s.Cvp = d.Cvp;
        CopyPressure(d.Pap, s.Pap);

        var v = s.Ventilation;
        var dv = d.Ventilation;
        v.Pip = dv.Pip;
        v.Pmean = dv.Pmean;
        v.Peep = dv.Peep;
        v.RrSet = dv.RrSet;
        v.TvSet = dv.TvSet;
        v.MvSet = dv.MvSet;
        v.RrMeasured = dv.RrMeasured;
        v.TvMeasured = dv.TvMeasured;
        v.MvMeasured = dv.MvMeasured;
        v.RespRate = dv.RespRate;

        s.Co2.EtCo2 = d.Co2.EtCo2;
        s.Co2.AwRr = d.Co2.AwRr;
        s.Co2.ImCo2 = d.Co2.ImCo2;
        s.Co2.Shape = d.Co2.Shape;

        s.CardiacOutput.Cco = d.CardiacOutput.Cco;
        s.CardiacOutput.Cci = d.CardiacOutput.Cci;
        s.CardiacOutput.Sv = d.CardiacOutput.Sv;
        s.CardiacOutput.Svr = d.CardiacOutput.Svr;

        s.Temperature.T1 = d.Temperature.T1;
        s.Temperature.T2 = d.Temperature.T2;
        s.Svo2 = d.Svo2;
    }

    private static void Write(MonitorState s, Vitals p)
    {
        var ecg = s.Ecg;
        ecg.HeartRate = p.Hr;
        ecg.Rhythm = p.Rhythm;
        ecg.PvcPerMin = p.Pvc;
        ecg.CprActive = p.Cpr;

        s.Spo2.Spo2 = p.Spo2;
        s.Spo2.PulseRate = p.Pulse;
        s.Spo2.PerfusionIndex = p.Pi;

        SetPressure(s.Abp, p.AbpSys, p.AbpDia);
        s.Cvp = p.Cvp;
        SetPressure(s.Pap, p.PapSys, p.PapDia);

        // Ventilator settings stay; the measured breathing follows the patient.
        var v = s.Ventilation;
        v.RespRate = p.Rr;
        v.RrMeasured = p.Rr;
        if (p.Rr <= 0) v.TvMeasured = 0;
        v.MvMeasured = Math.Round(p.Rr * v.TvMeasured / 1000.0, 2, MidpointRounding.AwayFromZero);
        s.Co2.AwRr = p.Rr;
        s.Co2.EtCo2 = p.EtCo2;
        s.Co2.Shape = p.Shape;

        if (p.T1 is { } t1) s.Temperature.T1 = t1;
        if (p.T2 is { } t2) s.Temperature.T2 = t2;
        s.Svo2 = p.Svo2;

        // Under CPR the output is generated by the compressions, not by the (fibrillating) heart.
        SetCardiacOutput(s, p.Cpr ? ecg.CprRatePerMin : p.Hr, p.StrokeVolume);
    }

    private static void SetPressure(PressureState p, double systolic, double diastolic)
    {
        p.Systolic = systolic;
        p.Diastolic = diastolic;
        p.Mean = Math.Round(diastolic + (systolic - diastolic) / 3.0, MidpointRounding.AwayFromZero);
    }

    private static void CopyPressure(PressureState from, PressureState to)
    {
        to.Systolic = from.Systolic;
        to.Diastolic = from.Diastolic;
        to.Mean = from.Mean;
    }

    private static void SetCardiacOutput(MonitorState s, double rate, double strokeVolume)
    {
        var co = s.CardiacOutput;
        var bsa = Defaults.CardiacOutput.Cco / Defaults.CardiacOutput.Cci; // concept patient, ≈ 1.96 m²
        co.Sv = strokeVolume;
        co.Cco = Math.Round(rate * strokeVolume / 1000.0, 1, MidpointRounding.AwayFromZero);
        co.Cci = Math.Round(co.Cco / bsa, 1, MidpointRounding.AwayFromZero);
        co.Svr = co.Cco > 0 ? Math.Round(80 * (s.Abp.MeanOrComputed - s.Cvp) / co.Cco, MidpointRounding.AwayFromZero) : 0;
    }

    private sealed record Entry(SimulationPreset Preset, Vitals? Vitals)
    {
        public Entry(string id, string fallbackName, Vitals? vitals)
            : this(new SimulationPreset(id, "preset_" + id, fallbackName), vitals)
        {
        }
    }

    private sealed record Vitals(
        double Hr, EcgRhythm Rhythm, int Pvc,
        double Spo2, double Pulse, double Pi,
        double AbpSys, double AbpDia, double Cvp, double PapSys, double PapDia,
        double Rr, double EtCo2, double Svo2, double StrokeVolume,
        double? T1 = null, double? T2 = null, CapnoShape Shape = CapnoShape.Normal, bool Cpr = false);
}
