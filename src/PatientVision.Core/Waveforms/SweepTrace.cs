namespace PatientVision.Core.Waveforms;

/// <summary>One column of a sweep trace: the samples that fell into one horizontal pixel,
/// reduced to first / min / max / last so sharp R or S peaks survive decimation.</summary>
public readonly record struct SweepColumn(float First, float Min, float Max, float Last, bool MinFirst);

/// <summary>
/// Bedside-monitor sweep ("erase bar") trace in screen space. A write head moves left→right at a
/// fixed pixel speed and overwrites the previous sweep; a short erase gap runs ahead of the head.
/// Platform-neutral so the renderer of every platform (WinUI, Android) shares the exact algorithm.
/// </summary>
public sealed class SweepTrace
{
    private readonly float[] _first;
    private readonly float[] _min;
    private readonly float[] _max;
    private readonly float[] _last;
    private readonly int[] _minAt;
    private readonly int[] _maxAt;
    private readonly int[] _n;
    private readonly bool[] _valid;

    private double _head;           // fractional column of the write head, [0, Columns)
    private long _nextSample = -1;  // next absolute ring index to consume; -1 = not started

    public SweepTrace(int columns, int eraseGapColumns = 10)
    {
        if (columns < 2) throw new ArgumentOutOfRangeException(nameof(columns));
        Columns = columns;
        EraseGapColumns = Math.Clamp(eraseGapColumns, 0, columns - 1);
        _first = new float[columns];
        _min = new float[columns];
        _max = new float[columns];
        _last = new float[columns];
        _minAt = new int[columns];
        _maxAt = new int[columns];
        _n = new int[columns];
        _valid = new bool[columns];
    }

    public int Columns { get; }

    public int EraseGapColumns { get; }

    /// <summary>Column currently being written.</summary>
    public int HeadColumn => (int)_head;

    /// <summary>Fractional head position, for drawing a head marker.</summary>
    public double Head => _head;

    public bool IsValid(int column) => _valid[column];

    public SweepColumn GetColumn(int column) => new(
        _first[column], _min[column], _max[column], _last[column], _minAt[column] <= _maxAt[column]);

    /// <summary>Consume every sample the ring gained since the last call and advance the head.</summary>
    public void Advance(SampleRing ring, int sampleRate, double pxPerSecond)
    {
        if (pxPerSecond <= 0 || sampleRate <= 0) return;
        var samplesPerColumn = sampleRate / pxPerSecond;
        var step = 1.0 / samplesPerColumn;

        if (_nextSample < 0) _nextSample = ring.Count;
        if (_nextSample < ring.Oldest) _nextSample = ring.Oldest;

        // Never redraw more than one full sweep of backlog (e.g. after a freeze or a stall).
        var maxBacklog = (long)Math.Ceiling(samplesPerColumn * Columns);
        if (ring.Count - _nextSample > maxBacklog) _nextSample = ring.Count - maxBacklog;

        while (_nextSample < ring.Count)
        {
            var v = ring[_nextSample++];
            Write((int)_head, v);

            var before = (int)_head;
            _head += step;
            if (_head >= Columns) _head -= Columns;
            var after = (int)_head;
            if (after != before) StartColumn(after);
        }
    }

    /// <summary>Skip any backlog so the trace continues from "now" (call after un-freezing).</summary>
    public void Resync(SampleRing ring) => _nextSample = ring.Count;

    /// <summary>Blank the whole trace and restart the sweep at the left edge.</summary>
    public void Clear()
    {
        Array.Clear(_valid);
        Array.Clear(_n);
        _head = 0;
        _nextSample = -1;
    }

    private void StartColumn(int column)
    {
        _n[column] = 0;
        _valid[column] = false;
        for (var i = 1; i <= EraseGapColumns; i++)
        {
            var c = (column + i) % Columns;
            _valid[c] = false;
            _n[c] = 0;
        }
    }

    private void Write(int column, float v)
    {
        if (float.IsNaN(v))
        {
            // "No signal": leave the column empty so the trace shows a gap.
            _valid[column] = false;
            _n[column] = 0;
            return;
        }

        var k = _n[column];
        if (k == 0)
        {
            _first[column] = _min[column] = _max[column] = _last[column] = v;
            _minAt[column] = _maxAt[column] = 0;
        }
        else
        {
            if (v < _min[column]) { _min[column] = v; _minAt[column] = k; }
            if (v > _max[column]) { _max[column] = v; _maxAt[column] = k; }
            _last[column] = v;
        }

        _n[column] = k + 1;
        _valid[column] = true;
    }
}
