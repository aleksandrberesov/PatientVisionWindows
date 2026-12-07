using PatientVision.Core.Domain;

namespace PatientVision.App.Audio;

/// <summary>
/// Pure mono synthesis of every monitor sound: QRS beep, test tone, alarm patterns and the optional
/// Bluetooth keep-alive, mixed with smoothed bus gains and a transparent soft limiter. No device or
/// threading dependency (the Android port mirrors it 1:1); owned by a single render thread, and
/// <see cref="Render"/> never allocates.
/// <para>Mix headroom: keep-alive 0.03 + QRS 0.37 + alarm 0.55 = 0.95 at full volume, so the limiter
/// (knee 0.95, asymptote 1.0) only touches the rare case of a test tone stacked on an alarm pulse.</para>
/// <para>A master gain fades the whole mix in when the stream starts (and after a dropout) and out before
/// it stops, so the output never jumps between silence and the always-on keep-alive.</para>
/// </summary>
internal sealed class ToneSynth
{
    /// <summary>Peak of a QRS beep at QrsVolume = 1.</summary>
    public const double QrsPeak = 0.37;

    /// <summary>Peak of an alarm pulse or the test tone at AlarmVolume = 1.</summary>
    public const double AlarmPeak = 0.55;

    /// <summary>Keep-alive sub-bass: non-zero on the wire so Bluetooth A2DP links and power-saving
    /// endpoints never suspend (which would swallow short beeps), yet below what small speakers
    /// reproduce. Same 30 Hz / 0.03 (-30 dBFS) as the proven NeoCryBaby/CardioSimulator engine.</summary>
    public const double KeepAliveHz = 30.0;
    public const double KeepAliveLevel = 0.03;

    private const double TestHz = 880.0;
    private const double GainSmoothingSec = 0.010;
    private const double LimiterKnee = 0.95;

    /// <summary>Master fade length: stream start, stream stop and recovery after an output dropout.</summary>
    public const double MasterFadeSec = 0.030;

    private readonly ToneVoice[] _qrs;
    private readonly ToneVoice _test;
    private readonly AlarmSequencer _alarm;
    private readonly double _keepAliveInc;
    private readonly double _smoothing;
    private readonly double _masterStep;

    private int _qrsNext;
    private double _keepAlivePhase;
    private double _qrsGain, _alarmGain, _keepAliveGain;
    private double _qrsTarget, _alarmTarget, _keepAliveTarget;
    private bool _levelsSet;
    private double _master;          // 0..1 ramp position (shaped by a raised cosine)
    private double _masterTarget = 1.0;

    public ToneSynth(int sampleRate)
    {
        SampleRate = sampleRate;
        _qrs = new[] { new ToneVoice(Wavetable.Soft, sampleRate), new ToneVoice(Wavetable.Soft, sampleRate) };
        _test = new ToneVoice(Wavetable.Soft, sampleRate);
        _alarm = new AlarmSequencer(sampleRate);
        _keepAliveInc = KeepAliveHz / sampleRate;
        _smoothing = 1.0 - Math.Exp(-1.0 / (GainSmoothingSec * sampleRate));
        _masterStep = 1.0 / Math.Max(1.0, MasterFadeSec * sampleRate);
    }

    public int SampleRate { get; }

    /// <summary>Absolute index of the next sample <see cref="Render"/> will produce.</summary>
    public long Position { get; private set; }

    /// <summary>True once a <see cref="FadeOut"/> has fully completed: every further sample is exactly 0.</summary>
    public bool IsSilent => _masterTarget == 0.0 && _master <= 0.0;

    /// <summary>
    /// QRS tone pitch for an SpO2 reading, IntelliVue-style tone modulation: 880 Hz (A5) at 100 %,
    /// falling one octave per 30 % (0.4 semitone per %) to 440 Hz at 70 % and 349 Hz at the 60 % floor.
    /// A missing reading (NaN, &lt;= 0) gives the unmodulated 880 Hz tone.
    /// </summary>
    public static double QrsPitchHz(double spo2)
    {
        if (!(spo2 > 0)) return 880.0;
        return 880.0 * Math.Pow(2.0, (Math.Clamp(spo2, 60.0, 100.0) - 100.0) / 30.0);
    }

    /// <summary>Sets the target bus levels (0..1); gains glide there over ~10 ms. The first call snaps.</summary>
    public void SetLevels(double qrsVolume, double alarmVolume, bool keepAlive)
    {
        _qrsTarget = qrsVolume * QrsPeak;
        _alarmTarget = alarmVolume * AlarmPeak;
        _keepAliveTarget = keepAlive ? KeepAliveLevel : 0.0;
        if (_levelsSet) return;
        _levelsSet = true;
        _qrsGain = _qrsTarget;
        _alarmGain = _alarmTarget;
        _keepAliveGain = _keepAliveTarget;
    }

    /// <summary>Starts a QRS beep at the next rendered sample. Beeps alternate between two voices: a
    /// still-sounding previous beep fades out over the new beep's attack (equal-length raised cosines
    /// sum to 1), so even overlapping beeps of different pitch join without a kink or level jump.</summary>
    public void StartQrs(double frequencyHz)
    {
        _qrs[_qrsNext ^ 1].Release(ToneShape.Qrs.Attack);
        _qrs[_qrsNext].Start(frequencyHz, ToneShape.Qrs);
        _qrsNext ^= 1;
    }

    /// <summary>Starts the 0.4 s test tone (alarm bus) at the next rendered sample.</summary>
    public void StartTest() => _test.Start(TestHz, ToneShape.Test);

    /// <summary>Switches the alarm pattern (null = silence); see <see cref="AlarmSequencer.Set"/>.</summary>
    public void SetAlarm(AlarmPriority? priority) => _alarm.Set(priority);

    /// <summary>
    /// Fades the whole output to exactly 0 over <see cref="MasterFadeSec"/> (raised cosine). Call before
    /// the output stream is stopped or re-opened, so it never ends on a non-zero sample: an abrupt end of
    /// the always-on keep-alive tone is a step that speakers reproduce as a loud "pop".
    /// </summary>
    public void FadeOut() => _masterTarget = 0.0;

    /// <summary>
    /// The device played silence instead of our samples (buffer underrun / dropout). Restart the master
    /// gain from 0 so playback resumes with a fade-in instead of a second step. No effect while fading out.
    /// </summary>
    public void RecoverFromDropout()
    {
        if (_masterTarget > 0.0) _master = 0.0;
    }

    public void Render(Span<float> output)
    {
        var k = _smoothing;
        for (var i = 0; i < output.Length; i++)
        {
            _qrsGain += (_qrsTarget - _qrsGain) * k;
            _alarmGain += (_alarmTarget - _alarmGain) * k;
            _keepAliveGain += (_keepAliveTarget - _keepAliveGain) * k;

            var s = Wavetable.Sine.At(_keepAlivePhase) * _keepAliveGain;
            _keepAlivePhase = Wavetable.Advance(_keepAlivePhase, _keepAliveInc);
            s += (_qrs[0].Next() + _qrs[1].Next()) * _qrsGain;
            s += (_alarm.Next() + _test.Next()) * _alarmGain;

            if (_master != _masterTarget)
                _master = _master < _masterTarget
                    ? Math.Min(_masterTarget, _master + _masterStep)
                    : Math.Max(_masterTarget, _master - _masterStep);
            if (_master < 1.0) s *= ToneVoice.RaisedCosine(_master);

            output[i] = (float)SoftLimit(s);
        }
        Position += output.Length;
    }

    /// <summary>Identity below the knee, then a tanh curve (continuous value and slope) that never
    /// reaches 1.0, so the output can not hard-clip.</summary>
    private static double SoftLimit(double x)
    {
        var a = Math.Abs(x);
        if (a <= LimiterKnee) return x;
        var limited = LimiterKnee + (1.0 - LimiterKnee) * Math.Tanh((a - LimiterKnee) / (1.0 - LimiterKnee));
        return x < 0 ? -limited : limited;
    }
}
