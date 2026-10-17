using PatientVision.Core.Domain;

namespace PatientVision.Core.Waveforms;

/// <summary>Per-advance snapshot of the state fields that drive the heart.</summary>
internal readonly record struct CardiacInputs(EcgRhythm Rhythm, double HeartRate, int PvcPerMin, double AmplitudeMv);

/// <summary>
/// Beat scheduler shared by every cardiac channel. Pacemakers are <see cref="PhaseOscillator"/>s, so
/// rate changes never jump phase. A pacemaker firing commits a beat <see cref="ConductionLead"/>
/// seconds ahead (P onset → R for conducted beats, i.e. PR 160 ms + 40 ms to the R peak), which lets
/// the ECG draw P waves and early QRS waves without ever revising samples already written.
/// Rhythm rules: sinus with small RR variability (respiratory + random); AF with irregularly
/// irregular conduction; flutter with every n-th F wave conducted (n = 2..4 from the rate); SVT and
/// VT regular; complete AV block with P waves marching through a slow wide escape; VVI pacing.
/// PVCs follow a normal beat at ~62 % of the RR and block the next sinus conduction (full
/// compensatory pause).
/// </summary>
internal sealed class CardiacScheduler
{
    /// <summary>Time from a pacemaker firing to the R peak it produces (s).</summary>
    public const double ConductionLead = 0.2;

    /// <summary>Peak of the atrial contraction (CVP a wave) after the P onset (s).</summary>
    public const double AtrialKick = 0.17;

    private readonly WaveRandom _rng;
    private PhaseOscillator _atrial = new(0.6);
    private PhaseOscillator _ventricle = new(0.6);
    private int _flutterCount;
    private double _lastR = double.NaN;
    private double _pvcAccumulator;
    private double _pvcThreshold = 1.0;

    public CardiacScheduler(WaveRandom rng) => _rng = rng;

    public EventRing<ScheduledBeat> Beats { get; } = new(32);

    public EventRing<AtrialEvent> Atria { get; } = new(16);

    /// <summary>R time of the last beat that ejected (Stroke > 0); drives pulselessness.</summary>
    public double LastPerfusingR { get; private set; }

    /// <summary>Flutter circuit phase, [0, 1) (F-wave shape).</summary>
    public double FlutterPhase => _atrial.Phase;

    /// <summary>
    /// The rhythm changed at <paramref name="now"/>: drop events whose drawing has not started yet and
    /// seed the new pacemaker from the time since the last R so the change neither doubles a beat nor
    /// stalls.
    /// </summary>
    public void OnRhythmChanged(double now, double heartRate)
    {
        for (var i = 0; i < Beats.Capacity; i++)
        {
            ref var b = ref Beats[i];
            if (b.Used && !b.Cancelled && !b.Emitted && b.R - BeatMorphology.LeadIn > now) b.Cancelled = true;
        }
        for (var i = 0; i < Atria.Capacity; i++)
        {
            ref var a = ref Atria[i];
            if (a.Used && !a.Cancelled && a.Onset > now) a.Cancelled = true;
        }

        _lastR = LatestR();
        var since = double.IsNaN(_lastR) ? 0.5 : now - _lastR;
        var hr = Math.Max(heartRate, 10);
        _ventricle = new PhaseOscillator(Math.Clamp(since * hr / 60.0, 0, 0.9));
        _atrial = new PhaseOscillator(Math.Clamp((since + ConductionLead) * hr / 60.0, 0, 0.9));
        _flutterCount = 0;
    }

    /// <summary>Run the pacemakers over (t0, t0 + dt].</summary>
    public void Step(double t0, double dt, in CardiacInputs inp, double breathPhase)
    {
        var hr = inp.HeartRate;
        switch (inp.Rhythm)
        {
            case EcgRhythm.Sinus:
                if (_atrial.Step(dt, hr, out var off))
                {
                    var tf = t0 + off;
                    AddAtrial(tf, true);
                    Conduct(tf + ConductionLead, inp, breathPhase);
                    _atrial.Continue(SinusMultiplier(breathPhase), dt - off, hr);
                }
                break;

            case EcgRhythm.AtrialFibrillation:
                if (_ventricle.Step(dt, hr, out off))
                {
                    Conduct(t0 + off + ConductionLead, inp, breathPhase);
                    _ventricle.Continue(AfMultiplier(hr), dt - off, hr);
                }
                break;

            case EcgRhythm.AtrialFlutter:
                var ratio = FlutterRatio(hr);
                var flutterRate = hr * ratio;
                if (_atrial.Step(dt, flutterRate, out off))
                {
                    if (++_flutterCount >= ratio)
                    {
                        _flutterCount = 0;
                        Conduct(t0 + off + ConductionLead, inp, breathPhase);
                    }
                    _atrial.Continue(1.0, dt - off, flutterRate);
                }
                break;

            case EcgRhythm.Svt:
                if (_ventricle.Step(dt, hr, out off))
                {
                    Conduct(t0 + off + ConductionLead, inp, breathPhase);
                    _ventricle.Continue(Jitter(0.003), dt - off, hr);
                }
                break;

            case EcgRhythm.VentricularTachycardia:
                if (_ventricle.Step(dt, hr, out off))
                {
                    Schedule(t0 + off + ConductionLead, BeatKind.Ventricular, BeatMorph.Vt, 0.45, inp, breathPhase);
                    _ventricle.Continue(Jitter(0.005), dt - off, hr);
                }
                break;

            case EcgRhythm.CompleteAvBlock:
                var atrialRate = Math.Max(75, hr * 1.25);
                if (_atrial.Step(dt, atrialRate, out off))
                {
                    AddAtrial(t0 + off, true);
                    _atrial.Continue(Jitter(0.01), dt - off, atrialRate);
                }
                if (_ventricle.Step(dt, hr, out off))
                {
                    Schedule(t0 + off + ConductionLead, BeatKind.Ventricular, BeatMorph.Escape, 1.0, inp, breathPhase);
                    _ventricle.Continue(Jitter(0.01), dt - off, hr);
                }
                break;

            case EcgRhythm.Paced:
                if (_ventricle.Step(dt, hr, out off))
                {
                    Schedule(t0 + off + ConductionLead, BeatKind.Paced, BeatMorph.Paced, 0.9, inp, breathPhase);
                    _ventricle.Continue(1.0, dt - off, hr);
                }
                break;
        }
    }

    /// <summary>A beat of a recorded rhythm: mechanics and CVP follow it; the ECG comes from the recording.</summary>
    public void ScheduleRecorded(double r, double meanRr)
    {
        var rr = double.IsNaN(_lastR) ? meanRr : r - _lastR;
        ref var b = ref Beats.Next();
        b.Used = true;
        b.R = r;
        b.Kind = BeatKind.Normal;
        b.Morph = BeatMorph.Narrow;
        b.QtScale = BeatMorphology.QtScale(rr);
        b.Stroke = Filling(rr, meanRr);
        b.Period = meanRr;
        b.PulseScale = PulseKernels.TimeScale(meanRr);
        _lastR = r;
        LastPerfusingR = r;

        ref var a = ref Atria.Next();
        a.Used = true;
        a.Onset = r - ConductionLead;
    }

    /// <summary>A supraventricular impulse reaches the ventricles: a narrow beat, unless refractory,
    /// possibly followed by a PVC.</summary>
    private void Conduct(double r, in CardiacInputs inp, double breathPhase)
    {
        if (Blocked(r)) return;
        Schedule(r, BeatKind.Normal, BeatMorph.Narrow, 1.0, inp, breathPhase);
        MaybePvc(r, inp, breathPhase);
    }

    /// <summary>
    /// True when a conducted beat at <paramref name="r"/> falls into the refractory period of an
    /// ectopic beat (or would come too soon after any beat). A pending PVC that would come later than
    /// the conducted beat (the rate rose) is withdrawn instead.
    /// </summary>
    private bool Blocked(double r)
    {
        for (var i = 0; i < Beats.Capacity; i++)
        {
            ref var b = ref Beats[i];
            if (!b.Used || b.Cancelled || b.Morph != BeatMorph.Pvc) continue;
            var d = r - b.R;
            if (d >= -0.08 && d < Math.Max(0.32, 0.55 * b.Period)) return true;
            if (d < -0.08 && !b.Emitted)
            {
                b.Cancelled = true;
                _lastR = LatestR();
            }
        }
        return !double.IsNaN(_lastR) && r - _lastR < 0.25;
    }

    private void MaybePvc(double r, in CardiacInputs inp, double breathPhase)
    {
        if (inp.PvcPerMin <= 0 || inp.HeartRate <= 0) return;
        var hr = inp.HeartRate;
        _pvcAccumulator += inp.PvcPerMin / Math.Max(hr - inp.PvcPerMin, hr * 0.5);
        if (_pvcAccumulator < _pvcThreshold) return;
        _pvcAccumulator -= 1.0;
        _pvcThreshold = 0.5 + _rng.NextDouble();

        var rr = 60.0 / hr;
        var coupling = Math.Min(Math.Max(0.62 * rr, 0.30), rr - 0.1);
        if (coupling < 0.28) return;
        Schedule(r + coupling, BeatKind.Ventricular, BeatMorph.Pvc, 0.5, inp, breathPhase);
    }

    private void Schedule(double r, BeatKind kind, BeatMorph morph, double stroke, in CardiacInputs inp, double breathPhase)
    {
        var period = 60.0 / Math.Max(inp.HeartRate, 10);
        var rr = double.IsNaN(_lastR) ? period : r - _lastR;
        ref var b = ref Beats.Next();
        b.Used = true;
        b.Synthetic = true;
        b.R = r;
        b.Kind = kind;
        b.Morph = morph;
        b.QtScale = BeatMorphology.QtScale(rr);
        b.Gain = inp.AmplitudeMv * (1.0 + 0.03 * Math.Sin(2 * Math.PI * breathPhase));
        b.Stroke = stroke * Filling(rr, period);
        b.Period = period;
        b.PulseScale = PulseKernels.TimeScale(period);
        _lastR = r;
        if (b.Stroke > 0) LastPerfusingR = r;
    }

    private void AddAtrial(double onset, bool visible)
    {
        // Atrial contraction during ventricular systole (AV dissociation) produces a cannon a wave.
        var kick = onset + AtrialKick;
        var cannon = false;
        for (var i = 0; i < Beats.Capacity; i++)
        {
            ref var b = ref Beats[i];
            if (b.Used && !b.Cancelled && kick - b.R is > -0.04 and < 0.32 && b.Morph != BeatMorph.Narrow)
                cannon = true;
        }

        ref var a = ref Atria.Next();
        a.Used = true;
        a.Onset = onset;
        a.Visible = visible;
        a.Cannon = cannon;
    }

    private double LatestR()
    {
        var latest = double.NaN;
        for (var i = 0; i < Beats.Capacity; i++)
        {
            ref var b = ref Beats[i];
            if (b.Used && !b.Cancelled && (double.IsNaN(latest) || b.R > latest)) latest = b.R;
        }
        return latest;
    }

    /// <summary>Frank-Starling: the pulse grows with the filling time, relative to the nominal cycle.</summary>
    private static double Filling(double rr, double period) => Math.Clamp(Math.Sqrt(rr / period), 0.35, 1.12);

    /// <summary>Sinus RR factor: ±2.5 % respiratory sinus arrhythmia plus ~1 % random beat-to-beat.</summary>
    private double SinusMultiplier(double breathPhase) =>
        Math.Clamp(1.0 + 0.012 * _rng.NextGaussian(), 0.96, 1.04) * (1.0 - 0.025 * Math.Sin(2 * Math.PI * breathPhase));

    /// <summary>AF: log-normal RR factor (mean 1, CV ≈ 25 %), never shorter than 280 ms.</summary>
    private double AfMultiplier(double hr)
    {
        var m = Math.Exp(0.25 * _rng.NextGaussian() - 0.03125);
        return Math.Max(Math.Clamp(m, 0.45, 2.0), 0.28 * hr / 60.0);
    }

    private double Jitter(double sd) => Math.Clamp(1.0 + sd * _rng.NextGaussian(), 1 - 4 * sd, 1 + 4 * sd);

    /// <summary>Conduction ratio n so that the flutter rate hr·n is closest to 300/min.</summary>
    public static int FlutterRatio(double hr) => hr <= 0 ? 4 : Math.Clamp((int)Math.Round(300.0 / hr), 2, 4);
}
