namespace PatientVision.Core.Waveforms;

/// <summary>
/// Fixed-capacity ring of float samples addressed by absolute sample index (0 = first sample ever
/// written). Consumers remember the last index they read and pull newer samples; anything older
/// than <see cref="Oldest"/> has been overwritten. Single writer, single reader, same thread.
/// </summary>
public sealed class SampleRing
{
    private readonly float[] _buffer;

    public SampleRing(int capacity)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        _buffer = new float[capacity];
    }

    public int Capacity => _buffer.Length;

    /// <summary>Total number of samples ever written; the next sample gets this index.</summary>
    public long Count { get; private set; }

    /// <summary>Oldest absolute index still readable.</summary>
    public long Oldest => Math.Max(0, Count - _buffer.Length);

    public void Add(float value)
    {
        _buffer[(int)(Count % _buffer.Length)] = value;
        Count++;
    }

    /// <summary>Sample at an absolute index in [Oldest, Count).</summary>
    public float this[long index]
    {
        get
        {
            if (index < Oldest || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
            return _buffer[(int)(index % _buffer.Length)];
        }
    }

    /// <summary>Most recent sample, or 0 when empty.</summary>
    public float Last => Count == 0 ? 0f : _buffer[(int)((Count - 1) % _buffer.Length)];

    public void Clear() => Count = 0;
}
