using PatientVision.Core.Domain;

namespace PatientVision.Core.Simulation;

/// <summary>
/// Oscillometric NBP measurement cycle (IntelliVue-like), driving <see cref="NbpState"/>.
/// A measurement lasts <see cref="MeasurementSeconds"/>: linear inflation to ≈ ABP systolic + 30 mmHg,
/// <see cref="DeflateSteps"/> deflation steps down to ≈ diastolic − 10, then a quick dump to 0. The result
/// is the patient's current ABP sys/dia plus a small deterministic noise, the mean is computed
/// (dia + (sys − dia) / 3) and <see cref="NbpState.LastMeasured"/> is set. A pulseless patient (VF, torsades,
/// asystole, CPR artefact or no ABP pulse pressure) yields "-?-", stored as NaN.
/// Modes: Manual (Start/Stop only), Auto (a measurement every IntervalMinutes, counted start to start),
/// Stat (back-to-back measurements for <see cref="StatSeriesSeconds"/>, then back to the previous mode).
/// A controller may also start/abort by setting <see cref="NbpState.Measuring"/> or switch to Stat through
/// <see cref="NbpState.Mode"/>; the cycle follows the state. Timing uses the frame time step, so it pauses
/// while the simulation is not running. UI thread only. The Android port mirrors this class one to one.
/// </summary>
public sealed class NbpCycle
{
    public const double InflateSeconds = 7;
    public const double DeflateSeconds = 20;
    public const double DumpSeconds = 3;
    public const int DeflateSteps = 12;
    public const double MeasurementSeconds = InflateSeconds + DeflateSeconds + DumpSeconds;
    public const double StatSeriesSeconds = 300;
    public const int MaxIntervalMinutes = 1440;

    /// <summary>Each deflation step drops quickly, then holds while oscillations are sampled.</summary>
    private const double StepDropSeconds = 0.3;

    private uint _rng;
    private bool _active;
    private double _t;
    private double _peak;
    private double _end;
    private double _sinceStart;
    private bool _stat;
    private double _statElapsed;
    private NbpMode _resumeMode = NbpMode.Auto;

    /// <param name="seed">Seed of the result noise (xorshift32), so runs are reproducible.</param>
    public NbpCycle(int seed = 1)
    {
        _rng = seed == 0 ? 0x9E3779B9u : unchecked((uint)seed);
    }

    /// <summary>Result noise amplitude: each of sys/dia gets a uniform integer offset in ±NoiseMmHg.</summary>
    public int NoiseMmHg { get; set; } = 3;

    /// <summary>Advance one frame. Call before <c>AlarmEngine.Evaluate</c> so NBP alarms see a fresh result.</summary>
    public void Tick(MonitorState state, double dtSeconds, DateTime now)
    {
        var settings = state.Settings;
        if (!settings.Running) return;
        var nbp = state.Nbp;
        if (settings.Standby)
        {
            if (_active || nbp.Measuring) Abort(nbp);
            if (_stat) EndStat(nbp);
            return;
        }

        var dt = double.IsFinite(dtSeconds) && dtSeconds > 0 ? dtSeconds : 0;
        if (nbp.Measuring != _active)
        {
            if (nbp.Measuring) Begin(state);
            else Abort(nbp);
        }
        if (nbp.Mode == NbpMode.Stat && !_stat) BeginStat(nbp.Mode);
        else if (nbp.Mode != NbpMode.Stat)
        {
            _stat = false;
            _resumeMode = nbp.Mode;
        }

        _sinceStart += dt;
        if (_stat) _statElapsed += dt;
        if (_active)
        {
            _t += dt;
            if (_t >= MeasurementSeconds) Complete(state, now);
            else nbp.CuffPressure = CuffPressureAt(_t);
        }
        if (_active) return;

        if (_stat)
        {
            if (_statElapsed < StatSeriesSeconds) Begin(state);
            else EndStat(nbp);
        }
        else if (nbp.Mode == NbpMode.Auto && _sinceStart >= Math.Max(1, nbp.IntervalMinutes) * 60.0)
        {
            Begin(state);
        }
    }

    /// <summary>NBP Start/Stop SmartKey: start a measurement, or abort the running one (and a Stat series).</summary>
    public void StartStop(MonitorState state, DateTime now)
    {
        var nbp = state.Nbp;
        if (_active || nbp.Measuring)
        {
            Abort(nbp);
            if (_stat || nbp.Mode == NbpMode.Stat) EndStat(nbp);
            return;
        }
        if (!state.Settings.Standby) Begin(state);
    }

    /// <summary>
    /// Change the mode and optionally the auto interval (1..<see cref="MaxIntervalMinutes"/> min). Stat starts
    /// a 5-minute series at once; Manual/Auto end a running Stat series (a running measurement completes).
    /// </summary>
    public void SetMode(MonitorState state, NbpMode mode, int? intervalMinutes, DateTime now)
    {
        var nbp = state.Nbp;
        if (intervalMinutes is int minutes && minutes > 0) nbp.IntervalMinutes = Math.Min(minutes, MaxIntervalMinutes);
        if (mode != NbpMode.Stat)
        {
            _stat = false;
            _resumeMode = mode;
            nbp.Mode = mode;
            return;
        }
        BeginStat(nbp.Mode);
        nbp.Mode = NbpMode.Stat;
        if (!_active && !state.Settings.Standby) Begin(state);
    }

    private void BeginStat(NbpMode current)
    {
        if (current != NbpMode.Stat) _resumeMode = current;
        _stat = true;
        _statElapsed = 0;
    }

    private void EndStat(NbpState nbp)
    {
        _stat = false;
        nbp.Mode = _resumeMode == NbpMode.Stat ? NbpMode.Manual : _resumeMode;
    }

    private void Begin(MonitorState state)
    {
        var abp = state.Abp;
        var (initial, max) = state.Patient.Category switch
        {
            PatientCategory.Adult => (165.0, 280.0),
            PatientCategory.Pediatric => (130.0, 230.0),
            _ => (100.0, 150.0),
        };
        if (HasPulse(state))
        {
            _peak = Math.Clamp(Math.Round(abp.Systolic) + 30, 60, max);
            _end = Math.Clamp(Math.Round(abp.Diastolic) - 10, 10, _peak - 20);
        }
        else
        {
            // No oscillations found: inflate to the initial pressure and deflate the whole range.
            _peak = initial;
            _end = 20;
        }
        _t = 0;
        _active = true;
        _sinceStart = 0;
        state.Nbp.Measuring = true;
        state.Nbp.CuffPressure = 0;
    }

    private void Complete(MonitorState state, DateTime now)
    {
        var nbp = state.Nbp;
        if (HasPulse(state))
        {
            var sys = Math.Max(1, Math.Round(state.Abp.Systolic) + Noise());
            var dia = Math.Clamp(Math.Round(state.Abp.Diastolic) + Noise(), 0, sys - 1);
            nbp.Systolic = sys;
            nbp.Diastolic = dia;
            nbp.Mean = Math.Round(dia + (sys - dia) / 3.0, MidpointRounding.AwayFromZero);
        }
        else
        {
            nbp.Systolic = double.NaN;
            nbp.Diastolic = double.NaN;
            nbp.Mean = double.NaN;
        }
        nbp.LastMeasured = now;
        nbp.Measuring = false;
        nbp.CuffPressure = 0;
        _active = false;
    }

    private void Abort(NbpState nbp)
    {
        _active = false;
        nbp.Measuring = false;
        nbp.CuffPressure = 0;
    }

    /// <summary>Cuff pressure (mmHg) at <paramref name="t"/> seconds into the measurement.</summary>
    private double CuffPressureAt(double t)
    {
        if (t < InflateSeconds) return _peak * t / InflateSeconds;
        var u = t - InflateSeconds;
        if (u < DeflateSeconds)
        {
            const double stepLength = DeflateSeconds / DeflateSteps;
            var step = Math.Min((int)(u / stepLength), DeflateSteps - 1);
            var tau = u - step * stepLength;
            var drop = (_peak - _end) / DeflateSteps;
            var from = _peak - step * drop;
            return tau < StepDropSeconds ? from - drop * (tau / StepDropSeconds) : from - drop;
        }
        u -= DeflateSeconds;
        return Math.Max(0, _end * (1 - u / DumpSeconds));
    }

    /// <summary>Oscillometry needs arterial pulsations: none in VF/torsades/asystole, under CPR artefact
    /// or without an ABP pulse pressure.</summary>
    private static bool HasPulse(MonitorState state)
    {
        if (state.Ecg.Rhythm is EcgRhythm.VentricularFibrillation or EcgRhythm.Torsades or EcgRhythm.Asystole) return false;
        if (state.Ecg.CprActive) return false;
        var abp = state.Abp;
        return double.IsFinite(abp.Systolic) && double.IsFinite(abp.Diastolic)
            && abp.Systolic >= 30 && abp.Systolic - abp.Diastolic >= 10;
    }

    /// <summary>Uniform integer in [−NoiseMmHg, +NoiseMmHg] from xorshift32 (portable to Kotlin).</summary>
    private int Noise()
    {
        if (NoiseMmHg <= 0) return 0;
        var x = _rng;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _rng = x;
        return (int)(x % (uint)(2 * NoiseMmHg + 1)) - NoiseMmHg;
    }
}
