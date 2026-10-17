using PatientVision.Core.Domain;

namespace PatientVision.App.Audio;

/// <summary>
/// Plays the continuous alarm pattern of one <see cref="AlarmPriority"/>, timed in samples. A change
/// of priority restarts the new pattern from its first pulse: immediately when the change falls between
/// pulses, otherwise after a 15 ms raised-cosine fade of the pulse that is sounding (no click).
/// Render-thread only; never allocates after construction.
/// </summary>
internal sealed class AlarmSequencer
{
    private const double FadeSec = 0.015;

    private readonly Compiled[] _patterns;
    private readonly int _fadeLength;

    private Compiled? _current;
    private Compiled? _pending;
    private int _pos;
    private int _pulse;
    private int _fadePos = -1;
    private double _phase;

    public AlarmSequencer(int sampleRate)
    {
        _patterns = new Compiled[3];
        _patterns[(int)AlarmPriority.Inop] = new Compiled(AlarmPattern.Inop, sampleRate);
        _patterns[(int)AlarmPriority.Medium] = new Compiled(AlarmPattern.Medium, sampleRate);
        _patterns[(int)AlarmPriority.High] = new Compiled(AlarmPattern.High, sampleRate);
        _fadeLength = Math.Max(1, (int)Math.Round(FadeSec * sampleRate));
    }

    /// <summary>Switches to the pattern of <paramref name="priority"/> (null = silence).</summary>
    public void Set(AlarmPriority? priority)
    {
        var target = priority is { } p ? _patterns[(int)p] : null;
        if (_fadePos >= 0)
        {
            _pending = target; // already fading out: just retarget
            return;
        }
        if (EnvelopeAtCursor() == 0.0)
        {
            Switch(target);
            return;
        }
        _pending = target;
        _fadePos = 0;
    }

    /// <summary>Next sample in [-1, 1].</summary>
    public double Next()
    {
        var p = _current;
        if (p is null) return 0.0;

        while (_pulse < p.Count && _pos >= p.End[_pulse]) _pulse++;

        var s = 0.0;
        if (_pulse < p.Count && _pos >= p.Start[_pulse])
        {
            var n = _pos - p.Start[_pulse];
            if (n == 0) _phase = 0.0;
            s = Wavetable.Rich.At(_phase) * p.Envelope(n);
            _phase = Wavetable.Advance(_phase, p.Increment[_pulse]);
        }

        if (++_pos >= p.CycleLength)
        {
            _pos = 0;
            _pulse = 0;
        }

        if (_fadePos >= 0)
        {
            s *= ToneVoice.RaisedCosine(1.0 - (double)_fadePos / _fadeLength);
            if (++_fadePos >= _fadeLength) Switch(_pending);
        }
        return s;
    }

    private double EnvelopeAtCursor()
    {
        var p = _current;
        if (p is null) return 0.0;
        var i = _pulse;
        while (i < p.Count && _pos >= p.End[i]) i++;
        return i < p.Count && _pos >= p.Start[i] ? p.Envelope(_pos - p.Start[i]) : 0.0;
    }

    private void Switch(Compiled? target)
    {
        _current = target;
        _pending = null;
        _fadePos = -1;
        _pos = 0;
        _pulse = 0;
    }

    /// <summary>An <see cref="AlarmPattern"/> converted to sample positions for one sample rate.</summary>
    private sealed class Compiled
    {
        public Compiled(AlarmPattern pattern, int sampleRate)
        {
            Count = pattern.Pulses.Count;
            Start = new int[Count];
            End = new int[Count];
            Increment = new double[Count];
            Width = (int)Math.Round(pattern.PulseWidth * sampleRate);
            Ramp = Math.Max(1, (int)Math.Round(pattern.Ramp * sampleRate));
            CycleLength = (int)Math.Round(pattern.Cycle * sampleRate);
            for (var i = 0; i < Count; i++)
            {
                Start[i] = (int)Math.Round(pattern.Pulses[i].Start * sampleRate);
                End[i] = Start[i] + Width;
                Increment[i] = pattern.Pulses[i].FrequencyHz / sampleRate;
            }
        }

        public int Count { get; }
        public int[] Start { get; }
        public int[] End { get; }
        public double[] Increment { get; }
        public int Width { get; }
        public int Ramp { get; }
        public int CycleLength { get; }

        /// <summary>Raised-cosine rise and fall; exactly 0 at the first sample of a pulse.</summary>
        public double Envelope(int n)
        {
            if (n < Ramp) return ToneVoice.RaisedCosine((double)n / Ramp);
            var tail = Width - n;
            return tail < Ramp ? ToneVoice.RaisedCosine((double)tail / Ramp) : 1.0;
        }
    }
}
