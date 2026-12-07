using System.Diagnostics;
using PatientVision.Core.Domain;

namespace PatientVision.App.Audio;

/// <summary>
/// Render-thread side of the tone engine for one output stream. Picks up the shared
/// <see cref="ToneControl"/> state at every block and places each queued one-shot at the exact sample
/// where it is heard <c>latency</c> seconds after it was requested, so beeps keep a constant delay
/// instead of jittering with the block size. Requests that are already more than 0.25 s overdue (the
/// device was away) are dropped rather than played in a burst. Never allocates after construction.
/// </summary>
internal sealed class ToneRenderer
{
    private const double MaxLateSec = 0.25;

    private readonly ToneControl _control;
    private readonly ToneSynth _synth;
    private readonly ToneCommand[] _pending = new ToneCommand[64];
    private readonly double _samplesPerTick;
    private readonly long _latencyTicks;
    private readonly long _maxLateSamples;

    private int _pendingStart;
    private int _pendingEnd;
    private AlarmPriority? _alarm;

    /// <param name="latencySec">Request-to-sound delay; must cover the stream's buffer lead plus one
    /// wake-up period, otherwise beeps just start at the next block.</param>
    public ToneRenderer(ToneControl control, int sampleRate, double latencySec)
    {
        _control = control;
        _synth = new ToneSynth(sampleRate);
        _samplesPerTick = (double)sampleRate / Stopwatch.Frequency;
        _latencyTicks = (long)(latencySec * Stopwatch.Frequency);
        _maxLateSamples = (long)(MaxLateSec * sampleRate);
    }

    /// <summary>Starts the end-of-stream fade; see <see cref="ToneSynth.FadeOut"/>.</summary>
    public void FadeOut() => _synth.FadeOut();

    /// <summary>True once the end-of-stream fade is complete (only zeros are rendered from here on).</summary>
    public bool IsSilent => _synth.IsSilent;

    /// <summary>The device ran dry and played silence; resume with a fade-in.</summary>
    public void RecoverFromDropout() => _synth.RecoverFromDropout();

    /// <summary>Fills <paramref name="output"/> (mono); <paramref name="playTimestamp"/> is the
    /// <see cref="Stopwatch"/> time at which its first sample reaches the device.</summary>
    public void Render(Span<float> output, long playTimestamp)
    {
        _synth.SetLevels(_control.QrsVolume, _control.AlarmVolume, _control.KeepAlive);
        var alarm = _control.Alarm;
        if (alarm != _alarm)
        {
            _alarm = alarm;
            _synth.SetAlarm(alarm);
        }

        Collect();
        var done = 0;
        while (_pendingStart < _pendingEnd)
        {
            var command = _pending[_pendingStart];
            var offset = (long)Math.Round((command.Timestamp + _latencyTicks - playTimestamp) * _samplesPerTick);
            if (offset >= output.Length) break; // due in a later block
            _pendingStart++;
            if (offset < -_maxLateSamples) continue;

            var at = (int)Math.Max(offset, done);
            _synth.Render(output[done..at]);
            done = at;
            if (command.Kind == ToneCommandKind.Qrs) _synth.StartQrs(command.FrequencyHz);
            else _synth.StartTest();
        }
        _synth.Render(output[done..]);
    }

    private void Collect()
    {
        if (_pendingStart > 0)
        {
            var n = _pendingEnd - _pendingStart;
            Array.Copy(_pending, _pendingStart, _pending, 0, n);
            _pendingStart = 0;
            _pendingEnd = n;
        }
        _pendingEnd += _control.Drain(_pending.AsSpan(_pendingEnd));
    }
}
