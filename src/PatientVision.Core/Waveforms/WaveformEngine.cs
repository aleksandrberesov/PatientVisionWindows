using System.Diagnostics.CodeAnalysis;
using PatientVision.Core.Domain;

namespace PatientVision.Core.Waveforms;

/// <summary>
/// Generates every waveform channel at one common sample rate from the <see cref="MonitorState"/>:
/// a 3-D heart-vector ECG projected on the 12 leads, pleth / ABP / PAP / CVP driven by the same
/// beats, and Paw / Flow / CO2 / Resp driven by a breath cycle. Deterministic for a given seed and
/// sequence of <see cref="Advance"/> calls; allocation-free per sample. Single-threaded: call it from
/// the thread that owns the state (the UI thread). The Android port mirrors this class 1:1.
/// </summary>
public sealed class WaveformEngine : IWaveformSource
{
    private const double RingSeconds = 32;
    private const int MaxRecordings = 32;

    private static readonly Vec3[] AtrialDirections =
    {
        new(0.020, 0.055, 0.045), new(0.015, 0.035, 0.060), new(0.040, 0.040, 0.020),
    };

    private static readonly Vec3[] VentricularDirections =
    {
        new(0.55, 0.75, -0.35), new(-0.45, 0.70, 0.45), new(0.80, -0.15, 0.50),
    };

    private static readonly Vec3 WanderDirection = new(0.2, 1.0, 0.4);
    private static readonly Vec3 DriftDirection = new(0.4, 1.0, 0.3);

    private readonly int _seed;
    private readonly double _dt;
    private readonly int _leadSamples;
    private readonly SampleRing[] _rings;
    private readonly float[] _leads = new float[12];
    private readonly Dictionary<string, RecordedRhythm> _recordings = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _recordingOrder = new();

    private WaveRandom _activityRng;
    private CardiacScheduler _heart;
    private RespiratorySynth _resp;
    private HemodynamicSynth _hemo;
    private readonly FibrillationBank _fWaves = new(AtrialDirections, 5.0, 7.5, 0.8);
    private readonly FibrillationBank _vf = new(VentricularDirections, 4.0, 8.0, 1.2);
    private readonly TorsadesGenerator _torsades = new();
    private readonly CprCompressions _cpr = new();

    private long _sampleIndex;
    private bool _modeSet;
    private EcgRhythm _rhythm;
    private RecordedRhythm? _playing;
    private long _playStart;
    private double _rhythmStart;
    private double _driftPhase1;
    private double _driftPhase2;

    // Per-advance input snapshot.
    private CardiacInputs _cardiacIn;
    private RespiratoryInputs _respIn;
    private HemodynamicInputs _hemoIn;
    private bool _leadsOff;
    private bool _sensorOff;
    private bool _cprActive;
    private double _cprRate;

    public WaveformEngine(int sampleRate = 500, int seed = 20261016)
    {
        if (sampleRate is < 50 or > 5000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        SampleRate = sampleRate;
        _seed = seed;
        _dt = 1.0 / sampleRate;
        _leadSamples = (int)Math.Round(CardiacScheduler.ConductionLead * sampleRate);
        _rings = new SampleRing[Enum.GetValues<WaveChannel>().Length];
        for (var i = 0; i < _rings.Length; i++) _rings[i] = new SampleRing((int)(RingSeconds * sampleRate));
        Reset();
    }

    public int SampleRate { get; }

    /// <summary>Simulation time in seconds (sum of all <see cref="Advance"/> steps since the last reset).</summary>
    public double Time { get; private set; }

    /// <summary>Raised at each QRS (R peak), with its sample-accurate simulation time. Raised from inside
    /// <see cref="Advance"/>; also raised while the leads are off (the heart keeps beating), so gate the
    /// QRS tone on <c>LeadsOff</c> if it must follow the ECG.</summary>
    public event Action<BeatEvent>? Beat;

    /// <summary>While a recorded rhythm plays: the heart rate from its R peaks (lead II); otherwise null.</summary>
    public double? MeasuredHeartRate => _playing?.HeartRate;

    public SampleRing GetRing(WaveChannel channel) => _rings[(int)channel];

    public bool HasRecordedRhythm(string pathology) =>
        !string.IsNullOrWhiteSpace(pathology) && _recordings.ContainsKey(pathology.Trim());

    /// <summary>
    /// Store a recorded rhythm (CardioSimulator raw ADC: baseline 1024, 1024 counts per mV) under its
    /// pathology id. Lead tokens are "I", "II", ..., "V6" (case-insensitive); missing leads are derived.
    /// Replacing the rhythm that is playing restarts its loop. Up to 32 rhythms are kept (oldest dropped).
    /// </summary>
    public void LoadRecordedRhythm(string pathology, int sampleRate, IReadOnlyDictionary<string, int[]> leadsAdc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pathology);
        ArgumentNullException.ThrowIfNull(leadsAdc);
        var key = pathology.Trim();
        var rhythm = RecordedRhythm.Create(sampleRate, leadsAdc, SampleRate);
        if (!_recordings.ContainsKey(key))
        {
            _recordingOrder.Enqueue(key);
            while (_recordingOrder.Count > MaxRecordings) _recordings.Remove(_recordingOrder.Dequeue());
        }
        _recordings[key] = rhythm;
    }

    /// <summary>Clear every channel and restart the simulation clock; loaded recordings are kept.
    /// Call <c>SweepTrace.Clear()</c> on the traces afterwards (ring indices restart at 0).</summary>
    [MemberNotNull(nameof(_heart), nameof(_activityRng), nameof(_resp), nameof(_hemo))]
    public void Reset()
    {
        var seed = (ulong)(uint)_seed << 8;
        _heart = new CardiacScheduler(new WaveRandom(seed + 1));
        _activityRng = new WaveRandom(seed + 2);
        _resp = new RespiratorySynth(new WaveRandom(seed + 3));
        _hemo = new HemodynamicSynth(new WaveRandom(seed + 4));
        _cpr.Reset();
        _torsades.Reset();
        _fWaves.Reset(_activityRng);
        _vf.Reset(_activityRng);
        _driftPhase1 = _activityRng.Range(0, 2 * Math.PI);
        _driftPhase2 = _activityRng.Range(0, 2 * Math.PI);
        foreach (var ring in _rings) ring.Clear();
        _sampleIndex = 0;
        Time = 0;
        _modeSet = false;
        _playing = null;
    }

    /// <summary>Generate every sample up to <see cref="Time"/> + <paramref name="dtSeconds"/>.</summary>
    public void Advance(double dtSeconds, MonitorState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!(dtSeconds > 0)) return;

        ReadInputs(state);
        Time += dtSeconds;
        var target = (long)Math.Floor(Time * SampleRate + 1e-6);
        while (_sampleIndex < target)
        {
            GenerateSample(_sampleIndex);
            _sampleIndex++;
        }
    }

    private void ReadInputs(MonitorState state)
    {
        var ecg = state.Ecg;
        var hr = double.IsFinite(ecg.HeartRate) ? Math.Clamp(ecg.HeartRate, 0, 350) : 0;
        var amplitude = double.IsFinite(ecg.AmplitudeMv) ? Math.Clamp(ecg.AmplitudeMv, 0, 10) : 1;

        var rhythm = ecg.Rhythm;
        RecordedRhythm? recording = null;
        if (rhythm == EcgRhythm.Recorded)
        {
            // A recorded rhythm that has not arrived (yet) is shown as sinus at the state's rate.
            if (ecg.RecordedPathology is { } id && _recordings.TryGetValue(id.Trim(), out var r)) recording = r;
            else rhythm = EcgRhythm.Sinus;
        }

        var now = _sampleIndex * _dt;
        if (!_modeSet || rhythm != _rhythm || !ReferenceEquals(recording, _playing))
        {
            _modeSet = true;
            _rhythm = rhythm;
            _rhythmStart = now;
            _heart.OnRhythmChanged(now, hr);
            if (rhythm == EcgRhythm.VentricularFibrillation) _vf.Reset(_activityRng);
            if (rhythm == EcgRhythm.Torsades) _torsades.Reset();
            _playing = recording;
            if (recording != null) StartPlayback(recording);
        }

        _cardiacIn = new CardiacInputs(rhythm, hr, Math.Max(0, ecg.PvcPerMin), amplitude);
        _leadsOff = ecg.LeadsOff;
        _cprActive = ecg.CprActive;
        _cprRate = double.IsFinite(ecg.CprRatePerMin) ? Math.Clamp(ecg.CprRatePerMin, 0, 200) : 0;

        var v = state.Ventilation;
        var rate = v.RespRate > 0 ? v.RespRate : state.Co2.AwRr > 0 ? state.Co2.AwRr : 0;
        var tidal = v.TvMeasured > 0 ? v.TvMeasured : v.TvSet;
        _respIn = new RespiratoryInputs(Math.Min(rate, 120), v.Pip, v.Peep, Math.Max(0, tidal),
            state.Co2.EtCo2, state.Co2.ImCo2, state.Co2.Shape);

        _hemoIn = new HemodynamicInputs(state.Abp.Systolic, state.Abp.Diastolic, state.Pap.Systolic,
            state.Pap.Diastolic, state.Cvp, state.Spo2.PerfusionIndex);
        _sensorOff = state.Spo2.SensorOff;
    }

    private void StartPlayback(RecordedRhythm recording)
    {
        _playStart = _sampleIndex;
        var meanRr = MeanRr(recording);
        for (var j = 0; j < _leadSamples; j++)
            if (recording.IsPeak[j % recording.Length])
                _heart.ScheduleRecorded((_sampleIndex + j) * _dt, meanRr);
    }

    private void GenerateSample(long n)
    {
        var t = n * _dt;
        var t0 = t - _dt;

        _resp.Step(_dt, _respIn);
        _cpr.Step(t0, _dt, _cprActive, _cprRate);

        if (_playing != null)
        {
            var j = (int)((n - _playStart + _leadSamples) % _playing.Length);
            if (_playing.IsPeak[j]) _heart.ScheduleRecorded((n + _leadSamples) * _dt, MeanRr(_playing));
        }
        else
        {
            _heart.Step(t0, _dt, _cardiacIn, _resp.Phase);
            StepContinuousActivity(t0);
        }

        EmitBeats(t);
        WriteEcg(n, t);

        _hemo.Compute(t, _dt, _heart, _cpr, _resp.PawNorm, _hemoIn, out var pleth, out var abp, out var pap, out var cvp);
        Ring(WaveChannel.Pleth).Add(_sensorOff ? float.NaN : (float)pleth);
        Ring(WaveChannel.Abp).Add((float)abp);
        Ring(WaveChannel.Cvp).Add((float)cvp);
        Ring(WaveChannel.Pap).Add((float)pap);
        Ring(WaveChannel.Paw).Add((float)_resp.Paw);
        Ring(WaveChannel.Flow).Add((float)_resp.Flow);
        Ring(WaveChannel.Co2).Add((float)_resp.Co2);
        Ring(WaveChannel.Resp).Add((float)_resp.Resp);
    }

    private void StepContinuousActivity(double t0)
    {
        switch (_rhythm)
        {
            case EcgRhythm.AtrialFibrillation:
                _fWaves.Step(_dt, _activityRng);
                break;
            case EcgRhythm.VentricularFibrillation:
                _vf.Step(_dt, _activityRng);
                break;
            case EcgRhythm.Torsades:
                // Follows the state rate when it is plausible for torsades, else CardioSimulator's 250/min.
                var hr = _cardiacIn.HeartRate;
                var rate = hr >= 150 ? Math.Min(hr, 320) : 250;
                if (_torsades.Step(_dt, rate, out var off)) Beat?.Invoke(new BeatEvent(t0 + off, BeatKind.Ventricular));
                break;
        }
    }

    private void EmitBeats(double t)
    {
        // Pending beats are the newest entries; emit the due ones oldest first.
        var beats = _heart.Beats;
        var pending = 0;
        while (pending < beats.Capacity)
        {
            ref var b = ref beats.Back(pending);
            if (!b.Used || b.Emitted) break;
            pending++;
        }
        for (var age = pending - 1; age >= 0; age--)
        {
            ref var b = ref beats.Back(age);
            if (b.Cancelled || b.R > t) continue;
            b.Emitted = true;
            Beat?.Invoke(new BeatEvent(b.R, b.Kind));
        }
    }

    private void WriteEcg(long n, double t)
    {
        var amp = _cardiacIn.AmplitudeMv;
        var h = new Vec3();
        if (_playing == null) AddSyntheticHeartVector(t, amp, ref h);
        _cpr.AddArtefact(t, ref h);
        EcgLeadSystem.Project(h, _leads);

        if (_playing != null)
        {
            var idx = (int)((n - _playStart) % _playing.Length);
            for (var k = 0; k < 12; k++) _leads[k] += (float)(amp * _playing.Leads[k][idx]);
        }

        for (var k = 0; k < 12; k++) _rings[k].Add(_leadsOff ? float.NaN : _leads[k]);
    }

    private void AddSyntheticHeartVector(double t, double amp, ref Vec3 h)
    {
        var half = 0.5 * _dt;
        var beats = _heart.Beats;
        for (var age = 0; age < beats.Capacity; age++)
        {
            ref var b = ref beats.Back(age);
            if (!b.Used) break;
            var rel = t - b.R;
            if (rel > BeatMorphology.Tail) break;
            if (b.Cancelled || !b.Synthetic || rel < -BeatMorphology.LeadIn) continue;
            BeatMorphology.AddBeat(b.Morph, rel, b.QtScale, b.Gain, half, ref h);
        }

        var atria = _heart.Atria;
        for (var age = 0; age < atria.Capacity; age++)
        {
            ref var a = ref atria.Back(age);
            if (!a.Used) break;
            var rel = t - a.Onset;
            if (rel > 0.2) break;
            if (!a.Cancelled && a.Visible && rel >= 0) BeatMorphology.AddPWave(rel, amp, ref h);
        }

        switch (_rhythm)
        {
            case EcgRhythm.AtrialFibrillation:
                _fWaves.Add(amp, ref h);
                break;
            case EcgRhythm.AtrialFlutter:
                FlutterWave.Add(_heart.FlutterPhase, amp, ref h);
                break;
            case EcgRhythm.VentricularFibrillation:
                // Coarse at onset, fading towards fine VF over a few minutes.
                _vf.Add(amp * (0.30 + 0.55 * Math.Exp(-(t - _rhythmStart) / 180.0)), ref h);
                break;
            case EcgRhythm.Torsades:
                _torsades.Add(amp, ref h);
                break;
            case EcgRhythm.Asystole:
                var drift = 0.020 * Math.Sin(2 * Math.PI * 0.13 * t + _driftPhase1)
                    + 0.012 * Math.Sin(2 * Math.PI * 0.31 * t + _driftPhase2);
                h.Add(DriftDirection, drift);
                break;
        }

        // Tiny respiratory baseline wander.
        h.Add(WanderDirection, 0.012 * Math.Sin(2 * Math.PI * _resp.Phase));
    }

    private static double MeanRr(RecordedRhythm r) => r.HeartRate is { } hr ? 60.0 / hr : 1.0;

    private SampleRing Ring(WaveChannel channel) => _rings[(int)channel];
}
