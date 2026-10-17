namespace PatientVision.Core.Waveforms;

/// <summary>A ventricular activation, committed when scheduled (always at least
/// <see cref="BeatMorphology.LeadIn"/> ahead of the sample being generated).</summary>
internal struct ScheduledBeat
{
    public bool Used;
    public bool Cancelled;
    public bool Emitted;

    /// <summary>Draw the QRS-T from the vector model (false while a recorded rhythm plays).</summary>
    public bool Synthetic;

    /// <summary>R-peak time, simulation seconds.</summary>
    public double R;

    public BeatKind Kind;
    public BeatMorph Morph;

    /// <summary>Bazett factor of the preceding RR.</summary>
    public double QtScale;

    /// <summary>ECG amplitude multiplier (includes AmplitudeMv and respiratory modulation).</summary>
    public double Gain;

    /// <summary>Mechanical effectiveness: scales pleth / ABP / PAP pulses (0 = no pulse).</summary>
    public double Stroke;

    /// <summary>Nominal cycle length when scheduled (s): end of the pleth run-off.</summary>
    public double Period;

    /// <summary>Systolic time scale of the pulses, <see cref="PulseKernels.TimeScale"/> of
    /// <see cref="Period"/>.</summary>
    public double PulseScale;
}

/// <summary>An atrial depolarisation (P-wave onset). Drives the P wave and the CVP a wave.</summary>
internal struct AtrialEvent
{
    public bool Used;
    public bool Cancelled;

    public double Onset;

    /// <summary>Draw a P wave (false when atrial contraction is only inferred, e.g. recorded playback).</summary>
    public bool Visible;

    /// <summary>Atrium contracts against a closed tricuspid valve (AV dissociation): cannon a wave.</summary>
    public bool Cannon;
}

/// <summary>Fixed-capacity ring of events; the oldest entry is overwritten. Allocation-free. Events are
/// inserted in time order, so per-sample consumers walk back from the newest entry with
/// <see cref="Back"/> and stop at the first one that is too old.</summary>
internal sealed class EventRing<T> where T : struct
{
    private readonly T[] _items;
    private int _next;

    public EventRing(int capacity) => _items = new T[capacity];

    public int Capacity => _items.Length;

    public ref T this[int index] => ref _items[index];

    /// <summary>The entry inserted <paramref name="age"/> insertions before the newest (0 = newest).</summary>
    public ref T Back(int age) => ref _items[(_next - 1 - age + 2 * _items.Length) % _items.Length];

    /// <summary>Slot for a new event (the caller fills it, including its Used flag).</summary>
    public ref T Next()
    {
        ref var slot = ref _items[_next];
        _next = (_next + 1) % _items.Length;
        slot = default;
        return ref slot;
    }
}
