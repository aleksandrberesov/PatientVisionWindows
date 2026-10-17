namespace PatientVision.App.Audio;

/// <summary>Envelope of a one-shot tone, in seconds.</summary>
/// <param name="Attack">Raised-cosine rise from the current level to full.</param>
/// <param name="DecayTau">Exponential decay time constant over the whole tone; 0 = flat.</param>
/// <param name="Length">Total length including the release.</param>
/// <param name="Release">Raised-cosine fall to exactly zero at the end.</param>
internal readonly record struct ToneShape(double Attack, double DecayTau, double Length, double Release)
{
    /// <summary>QRS "blip": 3 ms attack, 70 ms decay, 15 ms release, 110 ms long.</summary>
    public static readonly ToneShape Qrs = new(0.003, 0.070, 0.110, 0.015);

    /// <summary>Settings "check sound": 0.4 s steady tone.</summary>
    public static readonly ToneShape Test = new(0.010, 0.0, 0.400, 0.030);
}

/// <summary>
/// A single re-triggerable enveloped oscillator (QRS beep, test tone). Phase runs continuously and a
/// re-trigger attacks from the level currently sounding, so overlapping beeps at very high heart rates
/// never produce a step (click).
/// </summary>
internal sealed class ToneVoice
{
    private readonly Wavetable _table;
    private readonly int _sampleRate;

    private double _phase;
    private double _phaseInc;
    private int _pos;
    private int _length;
    private int _attack;
    private int _releaseStart;
    private int _release;
    private double _decay;
    private double _decayFactor;
    private double _startLevel;
    private double _level;

    public ToneVoice(Wavetable table, int sampleRate)
    {
        _table = table;
        _sampleRate = sampleRate;
    }

    public bool Active => _pos < _length;

    /// <summary>Starts the tone. Re-starting a voice that is still sounding attacks from its current
    /// level with continuous phase (no step).</summary>
    public void Start(double frequencyHz, in ToneShape shape)
    {
        _startLevel = Active ? _level : 0.0;
        _phaseInc = frequencyHz / _sampleRate;
        _length = Math.Max(1, (int)Math.Round(shape.Length * _sampleRate));
        _attack = Math.Max(1, (int)Math.Round(shape.Attack * _sampleRate));
        _release = Math.Clamp((int)Math.Round(shape.Release * _sampleRate), 1, _length);
        _releaseStart = _length - _release;
        _decayFactor = shape.DecayTau > 0 ? Math.Exp(-1.0 / (shape.DecayTau * _sampleRate)) : 1.0;
        _decay = 1.0;
        _pos = 0;
    }

    /// <summary>Ends a sounding tone with a raised-cosine fade of <paramref name="seconds"/>; a tone
    /// already in its own release keeps it. Used to cross-fade a beep into the next one.</summary>
    public void Release(double seconds)
    {
        var n = Math.Max(1, (int)Math.Round(seconds * _sampleRate));
        if (!Active || _pos >= _releaseStart || _length - _pos <= n) return;
        _releaseStart = _pos;
        _release = n;
        _length = _pos + n;
    }

    /// <summary>Next sample in [-1, 1]; 0 when idle.</summary>
    public double Next()
    {
        if (_pos >= _length) return 0.0;

        var env = _pos < _attack
            ? _startLevel + (1.0 - _startLevel) * RaisedCosine((double)_pos / _attack)
            : 1.0;
        env *= _decay;
        if (_pos >= _releaseStart) env *= RaisedCosine((double)(_length - _pos) / _release);

        _level = env;
        _decay *= _decayFactor;
        _pos++;

        var s = _table.At(_phase) * env;
        _phase = Wavetable.Advance(_phase, _phaseInc);
        return s;
    }

    /// <summary>0 at x = 0 rising smoothly to 1 at x = 1.</summary>
    internal static double RaisedCosine(double x) => 0.5 - 0.5 * Math.Cos(Math.PI * x);
}
