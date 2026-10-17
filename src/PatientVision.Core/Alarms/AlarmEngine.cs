using PatientVision.Core.Domain;
using PatientVision.Core.Localization;

namespace PatientVision.Core.Alarms;

/// <summary>
/// IntelliVue-style alarm manager. Called once per frame on the UI thread, it derives the alarm list
/// (<see cref="MonitorState.Alarms"/>, highest priority first, then newest) from the vitals, the alarm limits
/// and alarms forced over TCP, and runs the Audio Pause countdown.
/// <list type="bullet">
/// <item>Red: Asystole, VFib/VTach (VF or torsades), VTach, Extreme Tachy/Brady, Desat, Apnea. They latch:
/// an unacknowledged red alarm stays listed after its condition ends, until Alarms Reset.</item>
/// <item>Yellow: limit alarms ("HR 135 &gt; 120"), Afib, PVCs/min High. They clear with their condition.</item>
/// <item>Cyan INOPs: LEADS OFF, SpO2 NO SENSOR, NBP MEASURE FAILED. They clear with their condition.</item>
/// </list>
/// Arrhythmia chain: Asystole/VFib/VTach supersede Extreme Tachy/Brady, Afib and PVCs; any red HR alarm
/// supersedes the HR limit alarms; Desat supersedes the SpO2 low limit; Apnea the awRR low limit.
/// ECG-derived alarms need ECG (no LEADS OFF), SpO2-derived alarms need the sensor. As on IntelliVue with
/// alarm source "Auto", pulse limit alarms are active only while ECG is unavailable (HR is the source
/// otherwise). Platform-neutral: the Android port mirrors these rules one to one.
/// </summary>
public sealed class AlarmEngine
{
    private readonly AlarmSlot _asystole = Red(AlarmCodes.Asystole, AlarmText.Asystole, "Asystole", "hr");
    private readonly AlarmSlot _vfibVtach = Red(AlarmCodes.VFibVTach, AlarmText.VFibVTach, "VFib/VTach", "hr");
    private readonly AlarmSlot _vtach = Red(AlarmCodes.VTach, AlarmText.VTach, "VTach", "hr");
    private readonly AlarmSlot _extremeTachy = Red(AlarmCodes.ExtremeTachy, AlarmText.ExtremeTachy, "Extreme Tachy", "hr");
    private readonly AlarmSlot _extremeBrady = Red(AlarmCodes.ExtremeBrady, AlarmText.ExtremeBrady, "Extreme Brady", "hr");
    private readonly AlarmSlot _desat = Red(AlarmCodes.Desat, AlarmText.Desat, "Desat", "spo2");
    private readonly AlarmSlot _apnea = Red(AlarmCodes.Apnea, AlarmText.Apnea, "Apnea", "co2");
    private readonly AlarmSlot _afib = new(AlarmCodes.Afib, AlarmPriority.Medium, "hr", AlarmText.Afib, "Afib");
    private readonly AlarmSlot _pvcHigh = new(AlarmCodes.PvcHigh, AlarmPriority.Medium, "pvc", AlarmText.PvcHigh, "PVCs/min High");
    private readonly AlarmSlot _leadsOff = new(AlarmCodes.LeadsOff, AlarmPriority.Inop, "hr", AlarmText.LeadsOff, "LEADS OFF");
    private readonly AlarmSlot _spo2NoSensor = new(AlarmCodes.Spo2NoSensor, AlarmPriority.Inop, "spo2", AlarmText.Spo2NoSensor, "SpO2 NO SENSOR");
    private readonly AlarmSlot _nbpFailed = new(AlarmCodes.NbpFailed, AlarmPriority.Inop, "nbp", AlarmText.NbpFailed, "NBP MEASURE FAILED");

    private readonly LimitAlarm _hr = new(AlarmCodes.Hr, AlarmText.LabelHr, "HR", "hr", 0);
    private readonly LimitAlarm _spo2 = new(AlarmCodes.Spo2, AlarmText.LabelSpo2, "SpO2", "spo2", 0);
    private readonly LimitAlarm _pulse = new(AlarmCodes.Pulse, AlarmText.LabelPulse, "Pulse", "pulse", 0);
    private readonly LimitAlarm _abpSys = new(AlarmCodes.AbpSys, AlarmText.LabelAbpSys, "ABPs", "abp", 0);
    private readonly LimitAlarm _abpDia = new(AlarmCodes.AbpDia, AlarmText.LabelAbpDia, "ABPd", "abp", 0);
    private readonly LimitAlarm _abpMean = new(AlarmCodes.AbpMean, AlarmText.LabelAbpMean, "ABPm", "abp", 0);
    private readonly LimitAlarm _cvp = new(AlarmCodes.Cvp, AlarmText.LabelCvp, "CVP", "cvp", 1);
    private readonly LimitAlarm _papSys = new(AlarmCodes.PapSys, AlarmText.LabelPapSys, "PAPs", "pap", 0);
    private readonly LimitAlarm _papDia = new(AlarmCodes.PapDia, AlarmText.LabelPapDia, "PAPd", "pap", 0);
    private readonly LimitAlarm _papMean = new(AlarmCodes.PapMean, AlarmText.LabelPapMean, "PAPm", "pap", 0);
    private readonly LimitAlarm _pip = new(AlarmCodes.Pip, AlarmText.LabelPip, "PIP", "paw", 0);
    private readonly LimitAlarm _etCo2 = new(AlarmCodes.EtCo2, AlarmText.LabelEtCo2, "etCO2", "co2", 0);
    private readonly LimitAlarm _awRr = new(AlarmCodes.AwRr, AlarmText.LabelAwRr, "awRR", "co2", 0);
    private readonly LimitAlarm _imCo2 = new(AlarmCodes.ImCo2, AlarmText.LabelImCo2, "imCO2", "co2", 0);
    private readonly LimitAlarm _cco = new(AlarmCodes.Cco, AlarmText.LabelCco, "CCO", "cco", 1);
    private readonly LimitAlarm _nbpSys = new(AlarmCodes.NbpSys, AlarmText.LabelNbpSys, "NBPs", "nbp", 0);
    private readonly LimitAlarm _nbpDia = new(AlarmCodes.NbpDia, AlarmText.LabelNbpDia, "NBPd", "nbp", 0);
    private readonly LimitAlarm _nbpMean = new(AlarmCodes.NbpMean, AlarmText.LabelNbpMean, "NBPm", "nbp", 0);
    private readonly LimitAlarm _t1 = new(AlarmCodes.T1, null, "T1", "temp", 1);
    private readonly LimitAlarm _t2 = new(AlarmCodes.T2, null, "T2", "temp", 1);
    private readonly LimitAlarm _svo2 = new(AlarmCodes.Svo2, AlarmText.LabelSvo2, "SvO2", "svo2", 0);

    /// <summary>Every computed slot, in clinical rank order (the tie-break of the alarm list).</summary>
    private readonly AlarmSlot[] _slots;
    private readonly Dictionary<string, AlarmSlot> _external = new(StringComparer.Ordinal);
    private readonly List<string> _staleExternal = new();
    private string? _language;
    private bool _dirty;
    private int _published;

    public AlarmEngine()
    {
        var limits = new[]
        {
            _hr, _spo2, _pulse, _abpSys, _abpDia, _abpMean, _cvp, _papSys, _papDia, _papMean, _pip,
            _etCo2, _awRr, _imCo2, _cco, _nbpSys, _nbpDia, _nbpMean, _t1, _t2, _svo2,
        };
        var slots = new List<AlarmSlot>
        {
            _asystole, _vfibVtach, _vtach, _extremeTachy, _extremeBrady, _desat, _apnea,
            _afib, _pvcHigh, _leadsOff, _spo2NoSensor, _nbpFailed,
        };
        foreach (var l in limits)
        {
            slots.Add(l.High);
            slots.Add(l.Low);
        }
        _slots = slots.ToArray();
    }

    /// <summary>Seconds a condition must hold before its alarm is listed (IntelliVue ≈ 3 s; 0 in tests).
    /// Not applied to NBP results (discrete measurements) or Apnea (see <see cref="ApneaDelaySeconds"/>).</summary>
    public double OnsetDelaySeconds { get; set; } = 3;

    /// <summary>Seconds without breaths before "Apnea" (IntelliVue default apnea time 20 s).</summary>
    public double ApneaDelaySeconds { get; set; } = 20;

    /// <summary>
    /// Advance one frame: re-derive the alarm list and count down Audio Pause. With
    /// <see cref="MonitorSettings.Running"/> false or in <see cref="MonitorSettings.Standby"/> the list is
    /// cleared (and the pause countdown is frozen while not running).
    /// </summary>
    public void Evaluate(MonitorState state, double dtSeconds, DateTime now)
    {
        var dt = double.IsFinite(dtSeconds) && dtSeconds > 0 ? dtSeconds : 0;
        var settings = state.Settings;
        if (settings.Running) CountDownPause(state, dt);
        if (!settings.Running || settings.Standby)
        {
            Suspend(state);
            return;
        }

        var language = Strings.Current;
        var relabel = !string.Equals(language, _language, StringComparison.Ordinal);
        _language = language;
        var f = new AlarmFrame(dt, now, Math.Max(0, OnsetDelaySeconds), relabel);

        EvaluateEcg(state, f);
        EvaluateSpo2(state, f);
        EvaluatePressures(state, f);
        EvaluateRespiration(state, f);
        EvaluateOther(state, f);
        EvaluateExternal(f);
        Publish(state);
    }

    /// <summary>
    /// Alarms Reset SmartKey: latched alarms whose condition has ended are removed; active alarms become
    /// acknowledged (no tone, no blinking) until they clear and occur again.
    /// </summary>
    public void AlarmsReset(MonitorState state, DateTime now)
    {
        var changed = false;
        foreach (var slot in _slots) changed |= slot.Acknowledge();
        foreach (var slot in _external.Values) changed |= slot.Acknowledge();
        RemoveStaleExternal();
        if (!changed) return;
        _dirty = true;
        Publish(state);
    }

    /// <summary>
    /// Audio Pause SmartKey: Normal → Paused for <paramref name="seconds"/>, Paused → Normal.
    /// Pressing it while audio is Off switches the audio back on (Normal).
    /// </summary>
    public void ToggleAudioPause(MonitorState state, double seconds = 120)
    {
        if (state.AlarmAudio == AlarmAudioState.Normal)
        {
            state.AlarmAudio = AlarmAudioState.Paused;
            state.AlarmPauseRemaining = double.IsFinite(seconds) && seconds > 0 ? seconds : 120;
            return;
        }
        state.AlarmAudio = AlarmAudioState.Normal;
        state.AlarmPauseRemaining = 0;
    }

    /// <summary>
    /// Priority of the tone to sound: the highest among unacknowledged listed alarms (latched red alarms
    /// included), or null when nothing is pending or the audio is paused/off.
    /// </summary>
    public AlarmPriority? AudibleTone(MonitorState state)
    {
        if (state.AlarmAudio != AlarmAudioState.Normal) return null;
        AlarmPriority? tone = null;
        foreach (var alarm in state.Alarms)
        {
            if (!alarm.Acknowledged && (tone is null || alarm.Priority > tone.Value)) tone = alarm.Priority;
        }
        return tone;
    }

    /// <summary>
    /// Force an alarm from a controller (TCP `alarm` message). It is listed on the next
    /// <see cref="Evaluate"/> without onset delay and follows the same acknowledge/latch rules as computed
    /// alarms. Raising an active code again updates its text, priority and parameter.
    /// </summary>
    public void RaiseExternal(string code, string text, AlarmPriority priority, string? parameter, DateTime now)
    {
        ArgumentException.ThrowIfNullOrEmpty(code);
        if (!_external.TryGetValue(code, out var slot))
        {
            slot = new AlarmSlot(code, priority, parameter);
            _external[code] = slot;
        }
        if (!slot.Forced) slot.ForcedAt = now;
        slot.Forced = true;
        slot.Priority = priority;
        slot.Parameter = parameter;
        slot.Text = text ?? "";
    }

    /// <summary>End a forced alarm: the condition is over (a red one latches until Alarms Reset).</summary>
    public void ClearExternal(string code)
    {
        if (code != null && _external.TryGetValue(code, out var slot)) slot.Forced = false;
    }

    private void EvaluateEcg(MonitorState state, in AlarmFrame f)
    {
        var ecg = state.Ecg;
        var ecgOn = !ecg.LeadsOff;
        var rhythm = ecg.Rhythm;
        var hrValid = ecgOn && double.IsFinite(ecg.HeartRate);
        var hr = hrValid ? Math.Round(ecg.HeartRate, MidpointRounding.AwayFromZero) : 0;

        _dirty |= _leadsOff.Step(f, ecg.LeadsOff, false, f.Delay);
        _dirty |= _asystole.Step(f, ecgOn && rhythm == EcgRhythm.Asystole, false, f.Delay);
        _dirty |= _vfibVtach.Step(f, ecgOn && rhythm is EcgRhythm.VentricularFibrillation or EcgRhythm.Torsades,
            _asystole.Present, f.Delay);
        _dirty |= _vtach.Step(f, ecgOn && rhythm == EcgRhythm.VentricularTachycardia,
            _asystole.Present || _vfibVtach.Present, f.Delay);

        var lethal = _asystole.Present || _vfibVtach.Present || _vtach.Present;
        _dirty |= _extremeTachy.Step(f, hrValid && hr > ExtremeTachyLimit(state), lethal, f.Delay);
        _dirty |= _extremeBrady.Step(f, hrValid && hr < ExtremeBradyLimit(state), lethal, f.Delay);

        var redHr = lethal || _extremeTachy.Present || _extremeBrady.Present;
        _dirty |= _hr.Step(f, ecg.HeartRate, state.Limits.Hr, ecgOn, redHr, redHr);
        _dirty |= _afib.Step(f, ecgOn && rhythm == EcgRhythm.AtrialFibrillation, lethal, f.Delay);

        var pvc = state.Limits.Pvc;
        _dirty |= _pvcHigh.Step(f, ecgOn && pvc.Enabled && ecg.PvcPerMin > pvc.High, lethal, f.Delay);
    }

    private void EvaluateSpo2(MonitorState state, in AlarmFrame f)
    {
        var spo2 = state.Spo2;
        var sensorOn = !spo2.SensorOff;
        var limit = state.Limits.Spo2;

        _dirty |= _spo2NoSensor.Step(f, spo2.SensorOff, false, f.Delay);
        var desat = sensorOn && double.IsFinite(spo2.Spo2)
            && Math.Round(spo2.Spo2, MidpointRounding.AwayFromZero) < limit.Low - 10;
        _dirty |= _desat.Step(f, desat, false, f.Delay);
        _dirty |= _spo2.Step(f, spo2.Spo2, limit, sensorOn, suppressLow: _desat.Present);
        // Alarm source "Auto": pulse alarms only while HR from ECG is unavailable.
        _dirty |= _pulse.Step(f, spo2.PulseRate, state.Limits.Pulse, sensorOn && state.Ecg.LeadsOff);
    }

    private void EvaluatePressures(MonitorState state, in AlarmFrame f)
    {
        var limits = state.Limits;
        var abp = state.Abp;
        _dirty |= _abpSys.Step(f, abp.Systolic, limits.AbpSys, abp.Zeroed);
        _dirty |= _abpDia.Step(f, abp.Diastolic, limits.AbpDia, abp.Zeroed);
        _dirty |= _abpMean.Step(f, abp.MeanOrComputed, limits.AbpMean, abp.Zeroed);
        _dirty |= _cvp.Step(f, state.Cvp, limits.Cvp, true);
        var pap = state.Pap;
        _dirty |= _papSys.Step(f, pap.Systolic, limits.PapSys, pap.Zeroed);
        _dirty |= _papDia.Step(f, pap.Diastolic, limits.PapDia, pap.Zeroed);
        _dirty |= _papMean.Step(f, pap.MeanOrComputed, limits.PapMean, pap.Zeroed);

        // NBP alarms come only from a completed measurement and fire at once (no onset delay).
        var nbp = state.Nbp;
        var result = !nbp.Measuring && nbp.LastMeasured.HasValue;
        _dirty |= _nbpFailed.Step(f, result && !double.IsFinite(nbp.Systolic), false, 0);
        _dirty |= _nbpSys.Step(f, nbp.Systolic, limits.NbpSys, result, immediate: true);
        _dirty |= _nbpDia.Step(f, nbp.Diastolic, limits.NbpDia, result, immediate: true);
        _dirty |= _nbpMean.Step(f, nbp.MeanOrComputed, limits.NbpMean, result, immediate: true);
    }

    private void EvaluateRespiration(MonitorState state, in AlarmFrame f)
    {
        var limits = state.Limits;
        var co2 = state.Co2;
        // No breaths = the respiration waves are flat (same rule as the waveform engine).
        var noBreaths = !(state.Ventilation.RespRate > 0) && !(co2.AwRr > 0);
        _dirty |= _apnea.Step(f, noBreaths, false, Math.Max(0, ApneaDelaySeconds));
        _dirty |= _pip.Step(f, state.Ventilation.Pip, limits.Pip, true);
        _dirty |= _etCo2.Step(f, co2.EtCo2, limits.EtCo2, true);
        _dirty |= _awRr.Step(f, co2.AwRr, limits.AwRr, true, suppressLow: _apnea.Present);
        _dirty |= _imCo2.Step(f, co2.ImCo2, limits.ImCo2, true);
    }

    private void EvaluateOther(MonitorState state, in AlarmFrame f)
    {
        var limits = state.Limits;
        var temp = state.Temperature;
        _dirty |= _cco.Step(f, state.CardiacOutput.Cco, limits.Cco, true);
        _dirty |= _t1.Step(f, temp.T1, limits.T1, true, label: temp.T1Label);
        _dirty |= _t2.Step(f, temp.T2, limits.T2, true, label: temp.T2Label);
        _dirty |= _svo2.Step(f, state.Svo2, limits.Svo2, true);
    }

    private void EvaluateExternal(in AlarmFrame f)
    {
        foreach (var slot in _external.Values) _dirty |= slot.Step(f, slot.Forced, false, 0, slot.ForcedAt);
        RemoveStaleExternal();
    }

    /// <summary>Forget external alarms that are neither forced nor listed any more.</summary>
    private void RemoveStaleExternal()
    {
        foreach (var slot in _external.Values)
        {
            if (!slot.Forced && slot.Alarm is null) _staleExternal.Add(slot.Code);
        }
        if (_staleExternal.Count == 0) return;
        foreach (var code in _staleExternal) _external.Remove(code);
        _staleExternal.Clear();
    }

    /// <summary>Monitor stopped or in standby: no alarms; forced external alarms come back on resume.</summary>
    private void Suspend(MonitorState state)
    {
        foreach (var slot in _slots) slot.Reset();
        foreach (var slot in _external.Values) slot.Reset();
        RemoveStaleExternal();
        if (state.Alarms.Count > 0) state.Alarms.Clear();
        _published = 0;
        _dirty = false;
    }

    /// <summary>Rebuild <see cref="MonitorState.Alarms"/> when the listing changed (no allocation).</summary>
    private void Publish(MonitorState state)
    {
        var list = state.Alarms;
        if (!_dirty && list.Count == _published) return;
        list.Clear();
        foreach (var slot in _slots)
        {
            if (slot.Alarm is { } alarm) list.Add(alarm);
        }
        foreach (var slot in _external.Values)
        {
            if (slot.Alarm is { } alarm) list.Add(alarm);
        }
        AlarmOrder.Sort(list);
        _published = list.Count;
        _dirty = false;
    }

    private static void CountDownPause(MonitorState state, double dt)
    {
        if (state.AlarmAudio != AlarmAudioState.Paused) return;
        state.AlarmPauseRemaining -= dt;
        if (state.AlarmPauseRemaining > 0) return;
        state.AlarmPauseRemaining = 0;
        state.AlarmAudio = AlarmAudioState.Normal;
    }

    /// <summary>
    /// "Extreme Tachy" threshold: HR high limit + 20, clamped to the tachy clamp (adult 160, pediatric 200,
    /// neonatal 220); the clamp alone when HR limits are disabled.
    /// </summary>
    internal static double ExtremeTachyLimit(MonitorState state)
    {
        var clamp = state.Patient.Category switch
        {
            PatientCategory.Adult => 160,
            PatientCategory.Pediatric => 200,
            _ => 220,
        };
        var hr = state.Limits.Hr;
        return hr.Enabled ? Math.Min(hr.High + 20, clamp) : clamp;
    }

    /// <summary>
    /// "Extreme Brady" threshold: HR low limit − 10, clamped to the brady clamp (adult 40, pediatric 50,
    /// neonatal 80); the clamp alone when HR limits are disabled.
    /// </summary>
    internal static double ExtremeBradyLimit(MonitorState state)
    {
        var clamp = state.Patient.Category switch
        {
            PatientCategory.Adult => 40,
            PatientCategory.Pediatric => 50,
            _ => 80,
        };
        var hr = state.Limits.Hr;
        return hr.Enabled ? Math.Max(hr.Low - 10, clamp) : clamp;
    }

    private static AlarmSlot Red(string code, string textKey, string fallback, string parameter) =>
        new(code, AlarmPriority.High, parameter, textKey, fallback);
}
