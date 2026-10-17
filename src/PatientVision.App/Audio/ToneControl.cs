using System.Diagnostics;
using PatientVision.Core.Domain;

namespace PatientVision.App.Audio;

internal enum ToneCommandKind : byte { Qrs, Test }

/// <summary>A one-shot tone request, stamped with the <see cref="Stopwatch"/> time it was made.</summary>
internal readonly record struct ToneCommand(ToneCommandKind Kind, double FrequencyHz, long Timestamp);

/// <summary>
/// State shared between the callers (UI thread, any thread) and the audio render thread: volumes,
/// requested alarm priority, keep-alive switch and a fixed-size command ring. Every member is
/// allocation-free; the lock is held only for a few struct copies.
/// </summary>
internal sealed class ToneControl
{
    private const int Capacity = 64;
    private const int NoAlarm = -1;

    private readonly object _gate = new();
    private readonly ToneCommand[] _ring = new ToneCommand[Capacity];
    private int _head;
    private int _count;

    private double _qrsVolume = 0.3;
    private double _alarmVolume = 0.5;
    private int _alarm = NoAlarm;
    private volatile bool _keepAlive = true;

    /// <summary>0..1, linear amplitude.</summary>
    public double QrsVolume
    {
        get => Volatile.Read(ref _qrsVolume);
        set => Volatile.Write(ref _qrsVolume, Sanitize(value));
    }

    /// <summary>0..1, linear amplitude.</summary>
    public double AlarmVolume
    {
        get => Volatile.Read(ref _alarmVolume);
        set => Volatile.Write(ref _alarmVolume, Sanitize(value));
    }

    public bool KeepAlive
    {
        get => _keepAlive;
        set => _keepAlive = value;
    }

    public AlarmPriority? Alarm
    {
        get => Decode(Volatile.Read(ref _alarm));
        set => Volatile.Write(ref _alarm, value is { } p ? (int)p : NoAlarm);
    }

    /// <summary>Queues a command; when the ring is full the oldest one is dropped.</summary>
    public void Post(in ToneCommand command)
    {
        lock (_gate)
        {
            if (_count == Capacity)
            {
                _head = (_head + 1) % Capacity;
                _count--;
            }
            _ring[(_head + _count) % Capacity] = command;
            _count++;
        }
    }

    /// <summary>Moves up to <paramref name="destination"/>.Length queued commands out, oldest first.</summary>
    public int Drain(Span<ToneCommand> destination)
    {
        lock (_gate)
        {
            var n = Math.Min(_count, destination.Length);
            for (var i = 0; i < n; i++) destination[i] = _ring[(_head + i) % Capacity];
            _head = (_head + n) % Capacity;
            _count -= n;
            return n;
        }
    }

    private static AlarmPriority? Decode(int value) => value == NoAlarm ? null : (AlarmPriority)value;

    private static double Sanitize(double volume) => double.IsNaN(volume) ? 0.0 : Math.Clamp(volume, 0.0, 1.0);
}
