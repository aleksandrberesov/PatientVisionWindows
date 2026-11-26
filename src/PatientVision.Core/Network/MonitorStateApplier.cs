using PatientVision.Core.Domain;

namespace PatientVision.Core.Network;

/// <summary>
/// Maps inbound frames onto <see cref="MonitorState"/> (docs/protocol/tcp-protocol.md §7 lists every mapping).
/// Call on the UI thread, in arrival order. Values are clamped to sane ranges; missing fields keep the current value.
/// <para>The applier keeps two pieces of memory between frames: the synthetic rhythm that was showing before a
/// CardioSimulator <c>start</c> took the ECG over (restored by its <c>stop</c>), and <see cref="LastCprAt"/> so the
/// host can end the CPR artefact when <c>cpr</c> frames stop (<see cref="ExpireCpr"/>).</para>
/// </summary>
public sealed partial class MonitorStateApplier
{
    /// <summary>CPR artefact ends when no <c>cpr</c> frame arrived for this long (NeoCryBaby sends none on CPR end).</summary>
    public static readonly TimeSpan CprTimeout = TimeSpan.FromSeconds(3);

    private const double HoursPerYear = 24 * 365.25;

    private readonly Func<DateTime> _clock;
    private EcgRhythm? _rhythmBeforeEcg;
    private double _hrBeforeEcg;
    private double _pulseBeforeEcg;

    public MonitorStateApplier(Func<DateTime>? clock = null)
    {
        _clock = clock ?? (static () => DateTime.Now);
    }

    /// <summary>Wall-clock time of the last active <c>cpr</c> frame, or null.</summary>
    public DateTime? LastCprAt { get; private set; }

    /// <summary>Applies a server event: also stamps <see cref="LinkStatus.LastPeer"/> / <see cref="LinkStatus.LastMessageAt"/>.</summary>
    public ApplyResult Apply(MonitorState state, InboundMessage inbound, RhythmCache cache)
    {
        ArgumentNullException.ThrowIfNull(inbound);
        state.Link.LastPeer = inbound.Peer;
        state.Link.LastMessageAt = _clock();
        return Apply(state, inbound.Message, cache, inbound.Dialect);
    }

    /// <summary>
    /// Applies one frame. <paramref name="dialect"/> is the sending session's dialect; it only matters for <c>stop</c>
    /// (an ECG <c>stop</c> ends recorded playback, any other <c>stop</c> pauses the monitor). With
    /// <see cref="TcpDialect.Unknown"/> a <c>start</c> is classified by its content.
    /// </summary>
    public ApplyResult Apply(MonitorState state, TcpMessage message, RhythmCache cache, TcpDialect dialect = TcpDialect.Unknown)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(cache);
        var c = new Changes();
        switch (message)
        {
            case TcpMessage.VitalsMessage v: ApplyVitals(state, v, c); break;
            case TcpMessage.MonitorConfigMessage m: ApplyMonitorConfig(state, m, c); break;
            case TcpMessage.ClinicalStateMessage s: ApplyClinicalState(state, s, c); break;
            case TcpMessage.CprMessage cpr: ApplyCpr(state, cpr, c); break;
            case TcpMessage.LaborStateMessage labor: ApplyLaborState(state, labor, c); break;
            case TcpMessage.StartCommand start: ApplyStart(state, start, cache, dialect, c); break;
            case TcpMessage.StopCommand: ApplyStop(state, dialect, c); break;
            case TcpMessage.RhythmMessage rhythm: ApplyRhythm(state, rhythm, cache, c); break;
            case TcpMessage.PatientInfoMessage p: ApplyPatientInfo(state, p, c); break;
            case TcpMessage.ParametersMessage p: ApplyParameters(state, p, cache, c); break;
            case TcpMessage.AlarmLimitsMessage l: ApplyAlarmLimits(state, l, c); break;
            case TcpMessage.AlarmMessage a: ApplyAlarm(a, c); break;
            case TcpMessage.NibpMessage n: ApplyNibp(state, n, c); break;
            case TcpMessage.MonitorSettingsMessage s: ApplySettings(state, s, c); break;
        }
        return c.Build();
    }

    /// <summary>Host frame loop: ends the CPR artefact once <c>cpr</c> frames stopped for <see cref="CprTimeout"/>.
    /// Returns true when it cleared <see cref="EcgState.CprActive"/>.</summary>
    public bool ExpireCpr(MonitorState state, DateTime now)
    {
        if (!state.Ecg.CprActive || LastCprAt is not { } last || now - last < CprTimeout) return false;
        state.Ecg.CprActive = false;
        LastCprAt = null;
        return true;
    }

    // ---- NeoCryBaby patient dialect -------------------------------------------------------------------------

    private static void ApplyVitals(MonitorState s, TcpMessage.VitalsMessage v, Changes c)
    {
        if (Num(v.HeartRate, 0, 350, out var hr))
        {
            s.Ecg.HeartRate = hr;
            s.Spo2.PulseRate = hr;
            c.State = true;
        }
        if (Num(v.BpSystolic, 0, 300, out var sys))
        {
            s.Abp.Systolic = sys;
            s.Abp.Mean = null;
            c.State = true;
        }
        if (Num(v.BpDiastolic, 0, 300, out var dia))
        {
            s.Abp.Diastolic = dia;
            s.Abp.Mean = null;
            c.State = true;
        }
        if (Num(v.RespRate, 0, 150, out var rr))
        {
            s.Ventilation.RespRate = rr;
            s.Ventilation.RrMeasured = rr;
            s.Co2.AwRr = rr;
            c.State = true;
        }
        if (Num(v.Spo2 ?? v.Spo2Post ?? v.Spo2Pre, 0, 100, out var spo2))
        {
            s.Spo2.Spo2 = spo2;
            c.State = true;
        }
        if (Num(v.EtCo2, 0, 150, out var et))
        {
            s.Co2.EtCo2 = et;
            c.State = true;
        }
        if (Num(v.TempBody, 20, 45, out var t))
        {
            // T2 keeps its offset from T1 so the ΔT numeric stays what the scenario showed.
            var offset = s.Temperature.T2 - s.Temperature.T1;
            s.Temperature.T1 = t;
            s.Temperature.T2 = Math.Round(t + offset, 1);
            c.State = true;
        }
    }

    private static void ApplyMonitorConfig(MonitorState s, TcpMessage.MonitorConfigMessage m, Changes c)
    {
        if (Num(m.EcgAmplitudeMv, 0.05, 10, out var amp))
        {
            s.Ecg.AmplitudeMv = amp;
            c.State = true;
        }
        if (Num(m.PerfusionIndex, 0, 20, out var pi))
        {
            s.Spo2.PerfusionIndex = pi;
            c.State = true;
        }
        if (m.CapnoWaveformShape is >= (int)CapnoShape.Normal and <= (int)CapnoShape.Irregular)
        {
            s.Co2.Shape = (CapnoShape)m.CapnoWaveformShape.Value;
            c.State = true;
        }
    }

    private static void ApplyClinicalState(MonitorState s, TcpMessage.ClinicalStateMessage m, Changes c)
    {
        if (Num(m.AgeHours, 0, 150 * HoursPerYear, out var hours))
        {
            s.Patient.AgeYears = hours / HoursPerYear;
            c.State = true;
        }
        if (Num(m.WeightKg, 0, 500, out var weight))
        {
            s.Patient.WeightKg = weight;
            c.State = true;
        }
        if (Num(m.HeightCm, 0, 300, out var height))
        {
            s.Patient.HeightCm = height;
            c.State = true;
        }
        if (m.Gender is 0 or 1)
        {
            s.Patient.Gender = m.Gender;
            c.State = true;
        }
        if (Num(m.Cvp, -10, 50, out var cvp))
        {
            s.Cvp = cvp;
            c.State = true;
        }
        if (Num(m.CardiacOutput, 0, 30, out var co))
        {
            s.CardiacOutput.Cco = co;
            c.State = true;
        }
        if (Num(m.Peep, 0, 50, out var peep))
        {
            s.Ventilation.Peep = peep;
            c.State = true;
        }
        if (Num(m.TidalVolume, 0, 3000, out var tv))
        {
            s.Ventilation.TvSet = tv;
            s.Ventilation.TvMeasured = tv;
            c.State = true;
        }
    }

    private void ApplyCpr(MonitorState s, TcpMessage.CprMessage cpr, Changes c)
    {
        s.Ecg.CprActive = cpr.Active;
        LastCprAt = cpr.Active ? _clock() : null;
        if (Num(cpr.RatePerMin, 1, 300, out var rate)) s.Ecg.CprRatePerMin = rate;
        c.State = true;
    }

    // ---- MatrSim Labor ---------------------------------------------------------------------------------------

    /// <summary>
    /// A labour snapshot: the maternal heart rate (also the pleth pulse), respiratory rate and ECG rhythm. The frame
    /// repeats about once a second, so values and rhythm are only written when present, and a rhythm that is already
    /// showing changes nothing (no trace reset).
    /// </summary>
    private void ApplyLaborState(MonitorState s, TcpMessage.LaborStateMessage m, Changes c)
    {
        if (Num(m.MaternalHr, 0, 350, out var hr))
        {
            s.Ecg.HeartRate = hr;
            s.Spo2.PulseRate = hr;
            c.State = true;
        }
        if (Num(m.MaternalRr, 0, 150, out var rr))
        {
            s.Ventilation.RespRate = rr;
            s.Ventilation.RrMeasured = rr;
            s.Co2.AwRr = rr;
            c.State = true;
        }
        if (WireNames.ParseLaborRhythm(m.MaternalEcgRhythm) is { } rhythm)
        {
            ForgetBaseline(); // an explicit choice replaces whatever a CardioSimulator stop would restore
            SetSyntheticRhythm(s, rhythm, c);
        }
    }

    // ---- start / stop and the CardioSimulator ECG dialect ----------------------------------------------------

    private void ApplyStart(MonitorState s, TcpMessage.StartCommand start, RhythmCache cache, TcpDialect dialect, Changes c)
    {
        s.Settings.Running = true;
        c.State = true;
        if ((dialect == TcpDialect.Ecg || start.IsEcgStart) && start.Pathology is { } pathology)
        {
            PlayPathology(s, pathology, start.Name, cache, c);
        }
    }

    private void ApplyStop(MonitorState s, TcpDialect dialect, Changes c)
    {
        if (dialect != TcpDialect.Ecg)
        {
            s.Settings.Running = false;
            c.State = true;
            return;
        }
        // CardioSimulator stopped playback: back to the synthetic rhythm that showed before its start.
        // The recording's measured rate replaced HR / pulse while it played; restore them too.
        if (_rhythmBeforeEcg is not { } previous) return;
        var wasRecorded = s.Ecg.Rhythm == EcgRhythm.Recorded;
        SetSyntheticRhythm(s, previous, c);
        if (wasRecorded)
        {
            s.Ecg.HeartRate = _hrBeforeEcg;
            s.Spo2.PulseRate = _pulseBeforeEcg;
            c.State = true;
        }
        ForgetBaseline();
    }

    private static void ApplyRhythm(MonitorState s, TcpMessage.RhythmMessage rhythm, RhythmCache cache, Changes c)
    {
        // An edited copy of the rhythm that is playing right now: reload it (the server cached it already).
        if (s.Ecg.Rhythm != EcgRhythm.Recorded || s.Ecg.RecordedPathology != rhythm.Pathology) return;
        if (!cache.TryGet(rhythm.Pathology, out var recorded)) return;
        c.Load = recorded;
        c.Reset = true;
        c.State = true;
        s.Revision++;
    }

    /// <summary>
    /// Shows <paramref name="pathology"/>: CardioSimulator's synthetic ids (asystole, torsades) as synthetic rhythms,
    /// a cached recording as <see cref="EcgRhythm.Recorded"/>, otherwise the synthetic rhythm its manifest acronym maps
    /// to. Unknown and never sent: nothing changes.
    /// </summary>
    private void PlayPathology(MonitorState s, string pathology, string? name, RhythmCache cache, Changes c)
    {
        if (WireNames.SyntheticPathology(pathology) is { } synthetic)
        {
            RememberBaseline(s);
            SetSyntheticRhythm(s, synthetic, c);
            return;
        }
        if (cache.TryGet(pathology, out var recorded))
        {
            RememberBaseline(s);
            s.Ecg.Rhythm = EcgRhythm.Recorded;
            s.Ecg.RecordedPathology = pathology;
            s.Ecg.RecordedName = name ?? CatalogTitle(cache, pathology);
            s.Revision++;
            c.Load = recorded;
            c.Reset = true;
            c.State = true;
            return;
        }
        if (cache.Catalog.TryGet(pathology, out var entry))
        {
            foreach (var acronym in entry.Acronyms)
            {
                if (WireNames.RhythmFromAcronym(acronym) is not { } mapped) continue;
                RememberBaseline(s);
                SetSyntheticRhythm(s, mapped, c);
                return;
            }
        }
    }

    private void RememberBaseline(MonitorState s)
    {
        if (_rhythmBeforeEcg is not null) return;
        _rhythmBeforeEcg = s.Ecg.Rhythm == EcgRhythm.Recorded ? EcgRhythm.Sinus : s.Ecg.Rhythm;
        _hrBeforeEcg = s.Ecg.HeartRate;
        _pulseBeforeEcg = s.Spo2.PulseRate;
    }

    private void ForgetBaseline() => _rhythmBeforeEcg = null;

    private static void SetSyntheticRhythm(MonitorState s, EcgRhythm rhythm, Changes c)
    {
        var changed = s.Ecg.Rhythm != rhythm || s.Ecg.RecordedPathology is not null;
        s.Ecg.Rhythm = rhythm;
        s.Ecg.RecordedPathology = null;
        s.Ecg.RecordedName = null;
        if (!changed) return;
        s.Revision++;
        c.Reset = true;
        c.State = true;
    }

    private static string? CatalogTitle(RhythmCache cache, string pathology) =>
        cache.Catalog.TryGet(pathology, out var entry) ? entry.Title ?? entry.Name : null;

    // ---- helpers ---------------------------------------------------------------------------------------------

    /// <summary>True (and the clamped value) when <paramref name="value"/> is present and finite.</summary>
    private static bool Num(double? value, double min, double max, out double result)
    {
        if (value is { } v && double.IsFinite(v))
        {
            result = Math.Clamp(v, min, max);
            return true;
        }
        result = 0;
        return false;
    }

    private sealed class Changes
    {
        public bool State;
        public bool Reset;
        public bool Limits;
        public bool Settings;
        public RecordedRhythm? Load;
        public NbpCommand? Nbp;
        public AlarmCommand? Alarm;

        public ApplyResult Build() =>
            !State && !Reset && !Limits && !Settings && Load is null && Nbp is null && Alarm is null
                ? ApplyResult.None
                : new ApplyResult
                {
                    StateChanged = State,
                    ResetTraces = Reset,
                    AlarmLimitsChanged = Limits,
                    SettingsChanged = Settings,
                    LoadRhythm = Load,
                    NbpCommand = Nbp,
                    ForcedAlarm = Alarm,
                };
    }
}
