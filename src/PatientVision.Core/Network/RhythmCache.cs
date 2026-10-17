using System.Diagnostics.CodeAnalysis;

namespace PatientVision.Core.Network;

/// <summary>
/// Server-side store of recorded rhythms received via the CardioSimulator cache handshake, shared by every session
/// for the life of the server (a rhythm sent on one connection is still held after the client reconnects).
/// Keyed by <c>(pathology, hash)</c> like TemplateTCPServer: same pathology + a known hash → "ok"; new hash (the
/// instructor edited the rhythm) or unknown pathology → "no_data". A query without a hash matches by pathology alone.
/// <para>A stored rhythm answers to the hash PatientVision computes from its samples (<see cref="WaveformHash"/>) and
/// also to the hash of the <c>query</c> that asked for it, so a client hashing differently still hits the cache.</para>
/// Bounded: the least recently used rhythm is evicted beyond <see cref="Capacity"/>. Thread-safe.
/// </summary>
public sealed class RhythmCache
{
    public const int DefaultCapacity = 128;

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _byPathology = new(StringComparer.Ordinal);
    private RhythmCatalog _catalog = RhythmCatalog.Empty;
    private long _clock;

    public RhythmCache(int capacity = DefaultCapacity)
    {
        Capacity = Math.Max(1, capacity);
    }

    public int Capacity { get; }

    public int Count
    {
        get { lock (_gate) return _byPathology.Count; }
    }

    /// <summary>The last uploaded <c>manifest.txt</c> catalogue (empty until one arrives).</summary>
    public RhythmCatalog Catalog => Volatile.Read(ref _catalog);

    public void SetCatalog(RhythmCatalog catalog) => Volatile.Write(ref _catalog, catalog ?? RhythmCatalog.Empty);

    /// <summary>True when <paramref name="pathology"/> is held under <paramref name="hash"/> (any hash when null/empty).</summary>
    public bool Contains(string pathology, string? hash)
    {
        if (string.IsNullOrEmpty(pathology)) return false;
        lock (_gate)
        {
            if (!_byPathology.TryGetValue(pathology, out var entry)) return false;
            if (!string.IsNullOrEmpty(hash) && !entry.Hashes.Contains(hash)) return false;
            entry.LastUse = ++_clock;
            return true;
        }
    }

    /// <summary>
    /// Stores (or replaces) the rhythm for its pathology. <paramref name="queriedHash"/> is the hash of the
    /// <c>no_data</c> query this rhythm answers, when the session knows it.
    /// </summary>
    public RecordedRhythm Store(TcpMessage.RhythmMessage message, string? queriedHash = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        var hash = WaveformHash.Compute(message.Leads);
        var rhythm = new RecordedRhythm(
            message.Pathology,
            hash,
            message.Revision,
            message.SampleRate is >= RecordedRhythm.MinSampleRate and <= RecordedRhythm.MaxSampleRate
                ? message.SampleRate.Value
                : RecordedRhythm.DefaultSampleRate,
            message.Leads);

        lock (_gate)
        {
            var entry = new Entry(rhythm) { LastUse = ++_clock };
            entry.Hashes.Add(hash);
            if (!string.IsNullOrEmpty(queriedHash)) entry.Hashes.Add(queriedHash);
            _byPathology[message.Pathology] = entry;
            while (_byPathology.Count > Capacity) EvictOldest();
        }
        return rhythm;
    }

    public bool TryGet(string pathology, [NotNullWhen(true)] out RecordedRhythm? rhythm)
    {
        lock (_gate)
        {
            if (!string.IsNullOrEmpty(pathology) && _byPathology.TryGetValue(pathology, out var entry))
            {
                entry.LastUse = ++_clock;
                rhythm = entry.Rhythm;
                return true;
            }
        }
        rhythm = null;
        return false;
    }

    public void Clear()
    {
        lock (_gate) _byPathology.Clear();
    }

    private void EvictOldest()
    {
        string? oldest = null;
        var min = long.MaxValue;
        foreach (var (key, entry) in _byPathology)
        {
            if (entry.LastUse < min)
            {
                min = entry.LastUse;
                oldest = key;
            }
        }
        if (oldest is not null) _byPathology.Remove(oldest);
    }

    private sealed class Entry(RecordedRhythm rhythm)
    {
        public RecordedRhythm Rhythm { get; } = rhythm;
        public HashSet<string> Hashes { get; } = new(StringComparer.OrdinalIgnoreCase);
        public long LastUse { get; set; }
    }
}
