using PatientVision.Core.Domain;
using Pm = PatientVision.Core.Network.TcpMessage.ParametersMessage;

namespace PatientVision.Core.Network;

// PatientVision extensions (pv-1) → MonitorState.
public sealed partial class MonitorStateApplier
{
    /// <summary>Concept sweep speeds (design px/s) correspond to 25 mm/s (cardiac) and 6.25 mm/s (respiratory).</summary>

    private static void ApplyPatientInfo(MonitorState s, TcpMessage.PatientInfoMessage p, Changes c)
    {
        var patient = s.Patient;
        if (p.Name is { } name) patient.Name = name;
        if (p.Mrn is { } mrn) patient.Mrn = mrn;
        if (p.Bed is { } bed) patient.Bed = bed;
        if (p.Unit is { } unit) patient.Unit = unit;
        if (WireNames.ParseCategory(p.Category) is { } category && category != patient.Category)
        {
            patient.Category = category;
            s.Revision++;
        }
        if (p.Gender is 0 or 1) patient.Gender = p.Gender;
        if (Num(p.AgeYears, 0, 150, out var age)) patient.AgeYears = age;
        if (Num(p.WeightKg, 0, 500, out var weight)) patient.WeightKg = weight;
        if (Num(p.HeightCm, 0, 300, out var height)) patient.HeightCm = height;
        c.State = true;
    }

    private void ApplyParameters(MonitorState s, Pm p, RhythmCache cache, Changes c)
    {
        if (p.Ecg is { } ecg) ApplyEcgGroup(s, ecg, p.Spo2?.Pulse is not null, cache, c);
        if (p.Spo2 is { } spo2)
        {
            if (Num(spo2.Value, 0, 100, out var v)) s.Spo2.Spo2 = v;
            if (Num(spo2.Pulse, 0, 350, out var pulse)) s.Spo2.PulseRate = pulse;
            if (Num(spo2.Perf, 0, 20, out var perf)) s.Spo2.PerfusionIndex = perf;
            if (spo2.SensorOff is { } off) s.Spo2.SensorOff = off;
        }
        if (p.Abp is { } abp) ApplyPressure(s.Abp, abp);
        if (Num(p.Cvp, -10, 50, out var cvp)) s.Cvp = cvp;
        if (p.Pap is { } pap) ApplyPressure(s.Pap, pap);
        if (p.Paw is { } paw)
        {
            if (Num(paw.Pip, -20, 120, out var pip)) s.Ventilation.Pip = pip;
            if (Num(paw.Pmean, -20, 120, out var pmean)) s.Ventilation.Pmean = pmean;
            if (Num(paw.Peep, 0, 50, out var peep)) s.Ventilation.Peep = peep;
        }
        if (p.Flow is { } f)
        {
            var v = s.Ventilation;
            if (Num(f.RrSet, 0, 150, out var rrSet)) v.RrSet = rrSet;
            if (Num(f.TvSet, 0, 3000, out var tvSet)) v.TvSet = tvSet;
            if (Num(f.MvSet, 0, 60, out var mvSet)) v.MvSet = mvSet;
            if (Num(f.Rr, 0, 150, out var rr)) v.RrMeasured = rr;
            if (Num(f.Tv, 0, 3000, out var tv)) v.TvMeasured = tv;
            if (Num(f.Mv, 0, 60, out var mv)) v.MvMeasured = mv;
        }
        if (Num(p.RespRate, 0, 150, out var respRate)) s.Ventilation.RespRate = respRate;
        if (p.Co2 is { } co2)
        {
            if (Num(co2.Et, 0, 150, out var et)) s.Co2.EtCo2 = et;
            if (Num(co2.AwRr, 0, 150, out var awrr)) s.Co2.AwRr = awrr;
            if (Num(co2.Im, 0, 100, out var im)) s.Co2.ImCo2 = im;
            if (co2.Shape is >= (int)CapnoShape.Normal and <= (int)CapnoShape.Irregular) s.Co2.Shape = (CapnoShape)co2.Shape.Value;
        }
        if (p.Cco is { } cco)
        {
            if (Num(cco.Cco, 0, 30, out var co)) s.CardiacOutput.Cco = co;
            if (Num(cco.Cci, 0, 20, out var ci)) s.CardiacOutput.Cci = ci;
            if (Num(cco.Sv, 0, 300, out var sv)) s.CardiacOutput.Sv = sv;
            if (Num(cco.Svr, 0, 5000, out var svr)) s.CardiacOutput.Svr = svr;
        }
        if (p.Nbp is { } nbp) ApplyNbpResult(s, nbp);
        if (p.Temp is { } temp)
        {
            if (Num(temp.T1, 20, 45, out var t1)) s.Temperature.T1 = t1;
            if (Num(temp.T2, 20, 45, out var t2)) s.Temperature.T2 = t2;
        }
        if (Num(p.Svo2, 0, 100, out var svo2)) s.Svo2 = svo2;
        if (p.OtherBed is { } bed) ApplyOtherBed(s.OtherBed, bed);
        c.State = true;
    }

    private void ApplyEcgGroup(MonitorState s, Pm.EcgGroup ecg, bool pulseGiven, RhythmCache cache, Changes c)
    {
        if (Num(ecg.Hr, 0, 350, out var hr))
        {
            s.Ecg.HeartRate = hr;
            if (!pulseGiven) s.Spo2.PulseRate = hr; // keep the pleth pulse with the ECG unless told otherwise
        }
        var rhythm = WireNames.ParseRhythm(ecg.Rhythm);
        if (rhythm == EcgRhythm.Recorded || (rhythm is null && ecg.Pathology is not null))
        {
            if ((ecg.Pathology ?? s.Ecg.RecordedPathology) is { } pathology) PlayPathology(s, pathology, null, cache, c);
        }
        else if (rhythm is { } synthetic)
        {
            ForgetBaseline(); // an explicit choice replaces whatever a CardioSimulator stop would restore
            SetSyntheticRhythm(s, synthetic, c);
        }
        if (ecg.PvcPerMin is { } pvc) s.Ecg.PvcPerMin = Math.Clamp(pvc, 0, 100);
        if (Num(ecg.AmplitudeMv, 0.05, 10, out var amp)) s.Ecg.AmplitudeMv = amp;
        ApplyLeads(s, ecg.TopLead, ecg.BottomLead, c);
        if (ecg.LeadsOff is { } leadsOff) s.Ecg.LeadsOff = leadsOff;
    }

    private static void ApplyLeads(MonitorState s, string? top, string? bottom, Changes c)
    {
        var changed = false;
        if (EcgLeads.FromToken(top) is { } t && EcgLeads.ToToken(t) != s.Ecg.TopLead)
        {
            s.Ecg.TopLead = EcgLeads.ToToken(t);
            changed = true;
        }
        if (EcgLeads.FromToken(bottom) is { } b && EcgLeads.ToToken(b) != s.Ecg.BottomLead)
        {
            s.Ecg.BottomLead = EcgLeads.ToToken(b);
            changed = true;
        }
        if (!changed) return;
        s.Revision++;
        c.Reset = true;
        c.State = true;
    }

    /// <summary>sys/dia/mean; new sys or dia without a mean switches the mean to "computed".</summary>
    private static void ApplyPressure(PressureState target, Pm.PressureGroup p)
    {
        var any = false;
        if (Num(p.Sys, 0, 300, out var sys))
        {
            target.Systolic = sys;
            any = true;
        }
        if (Num(p.Dia, 0, 300, out var dia))
        {
            target.Diastolic = dia;
            any = true;
        }
        if (Num(p.Mean, 0, 300, out var mean)) target.Mean = mean;
        else if (any) target.Mean = null;
    }

    private void ApplyNbpResult(MonitorState s, Pm.PressureGroup p)
    {
        var nbp = s.Nbp;
        var any = false;
        if (Num(p.Sys, 0, 300, out var sys))
        {
            nbp.Systolic = sys;
            any = true;
        }
        if (Num(p.Dia, 0, 300, out var dia))
        {
            nbp.Diastolic = dia;
            any = true;
        }
        if (Num(p.Mean, 0, 300, out var mean))
        {
            nbp.Mean = mean;
            any = true;
        }
        else if (any)
        {
            nbp.Mean = null;
        }
        if (any) nbp.LastMeasured = _clock(); // a pushed NIBP value is a new reading
    }

    private static void ApplyOtherBed(OtherBedState bed, Pm.OtherBedGroup g)
    {
        if (g.Label is { } label) bed.Label = label;
        if (g.Bed is { } text) bed.BedText = text;
        if (Num(g.Hr, 0, 350, out var hr)) bed.HeartRate = hr;
        if (Num(g.Spo2, 0, 100, out var spo2)) bed.Spo2 = spo2;
        var pressure = false;
        if (Num(g.NbpSys, 0, 300, out var sys))
        {
            bed.NbpSystolic = sys;
            pressure = true;
        }
        if (Num(g.NbpDia, 0, 300, out var dia))
        {
            bed.NbpDiastolic = dia;
            pressure = true;
        }
        if (Num(g.NbpMean, 0, 300, out var mean)) bed.NbpMean = mean;
        else if (pressure) bed.NbpMean = Math.Round(bed.NbpDiastolic + (bed.NbpSystolic - bed.NbpDiastolic) / 3.0);
    }

    private static void ApplyAlarmLimits(MonitorState s, TcpMessage.AlarmLimitsMessage m, Changes c)
    {
        foreach (var (key, delta) in m.Limits)
        {
            if (LimitFor(s.Limits, key) is not { } limit) continue;
            if (delta.Low is { } low && double.IsFinite(low)) limit.Low = low;
            if (delta.High is { } high && double.IsFinite(high)) limit.High = high;
            if (delta.Enabled is { } enabled) limit.Enabled = enabled;
            if (limit.Low > limit.High) (limit.Low, limit.High) = (limit.High, limit.Low);
            c.Limits = true;
            c.State = true;
        }
    }

    /// <summary>Wire key → limit. Keys: hr, spo2, pulse, abp_sys/dia/mean, cvp, pap_sys/dia/mean, pip, etco2, awrr (rr),
    /// imco2, cco, nbp_sys/dia/mean (nibp_*), t1, t2, svo2, pvc.</summary>
    private static AlarmLimit? LimitFor(AlarmLimits l, string key) => key.Trim().ToLowerInvariant() switch
    {
        "hr" => l.Hr,
        "spo2" => l.Spo2,
        "pulse" => l.Pulse,
        "abp_sys" => l.AbpSys,
        "abp_dia" => l.AbpDia,
        "abp_mean" => l.AbpMean,
        "cvp" => l.Cvp,
        "pap_sys" => l.PapSys,
        "pap_dia" => l.PapDia,
        "pap_mean" => l.PapMean,
        "pip" => l.Pip,
        "etco2" => l.EtCo2,
        "awrr" or "rr" or "resp" => l.AwRr,
        "imco2" => l.ImCo2,
        "cco" => l.Cco,
        "nbp_sys" or "nibp_sys" => l.NbpSys,
        "nbp_dia" or "nibp_dia" => l.NbpDia,
        "nbp_mean" or "nibp_mean" => l.NbpMean,
        "t1" => l.T1,
        "t2" => l.T2,
        "svo2" => l.Svo2,
        "pvc" => l.Pvc,
        _ => null,
    };

    private static void ApplyAlarm(TcpMessage.AlarmMessage a, Changes c)
    {
        // Blank strings count as absent, so an empty code box in a controller falls back to CUSTOM.
        var alarmId = Clean(a.AlarmId);
        var code = Clean(a.Code) ?? alarmId;
        var text = Clean(a.Text) ?? code ?? "ALARM";
        var priority = WireNames.ParsePriority(a.Priority) ?? AlarmPriority.Medium;
        c.Alarm = new AlarmCommand(a.Active, alarmId, code ?? (a.Active ? "CUSTOM" : null), text, priority, Clean(a.Parameter));
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void ApplyNibp(MonitorState s, TcpMessage.NibpMessage n, Changes c)
    {
        if (n.IntervalMin is { } interval)
        {
            s.Nbp.IntervalMinutes = Math.Clamp(interval, 1, 240);
            c.State = true;
        }
        NbpCommandKind? kind = n.Command?.Trim().ToLowerInvariant() switch
        {
            "measure" or "start" => NbpCommandKind.Measure,
            "stop" or "cancel" => NbpCommandKind.Stop,
            "auto" => NbpCommandKind.Auto,
            "manual" => NbpCommandKind.Manual,
            "stat" => NbpCommandKind.Stat,
            _ => null,
        };
        if (kind is not { } k) return;
        switch (k)
        {
            case NbpCommandKind.Auto: s.Nbp.Mode = NbpMode.Auto; break;
            case NbpCommandKind.Manual: s.Nbp.Mode = NbpMode.Manual; break;
            case NbpCommandKind.Stat: s.Nbp.Mode = NbpMode.Stat; break;
        }
        c.State = true;
        c.Nbp = new NbpCommand(k, n.IntervalMin is null ? null : s.Nbp.IntervalMinutes);
    }

    private static void ApplySettings(MonitorState s, TcpMessage.MonitorSettingsMessage m, Changes c)
    {
        var st = s.Settings;
        var sweep = false;
        if (Num(m.CardiacSweepPxS ?? (m.SweepMmS is double cmm ? SweepSpeeds.CardiacPxPerSec(cmm) : null), 1, 2000, out var cardiac))
        {
            st.CardiacSweepPxPerSec = cardiac;
            sweep = true;
        }
        if (Num(m.RespSweepPxS ?? (m.RespSweepMmS is double rmm ? SweepSpeeds.RespPxPerSec(rmm) : null), 1, 2000, out var resp))
        {
            st.RespSweepPxPerSec = resp;
            sweep = true;
        }
        if (sweep) c.Reset = true;
        ApplyLeads(s, m.TopLead, m.BottomLead, c);
        if (Num(m.EcgGain, 0.25, 8, out var gain)) st.EcgGain = gain;
        if (m.QrsTone is { } tone) st.QrsToneEnabled = tone;
        if (m.AlarmVolume is { } alarmVolume) st.AlarmVolume = Math.Clamp(alarmVolume, 0, 10);
        if (m.QrsVolume is { } qrsVolume) st.QrsVolume = Math.Clamp(qrsVolume, 0, 10);
        if (m.Frozen is { } frozen) st.Frozen = frozen;
        if (m.Privacy is { } privacy) st.PrivacyMode = privacy;
        if (m.Standby is { } standby) st.Standby = standby;
        if (!string.IsNullOrWhiteSpace(m.Language)) st.LanguageTag = m.Language.Trim();
        if (m.Clock24h is { } clock) st.Use24HourClock = clock;
        c.Settings = true;
        c.State = true;
    }
}
