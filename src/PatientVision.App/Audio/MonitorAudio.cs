using System.Diagnostics;
using PatientVision.Core.Domain;
using PatientVision.Core.Waveforms;

namespace PatientVision.App.Audio;

/// <summary>
/// Monitor sounds: the SpO2-pitched QRS tone, IEC 60601-1-8 style alarm patterns and the settings
/// test tone, played through one always-open low-latency WASAPI stream.
/// <para>
/// Every member is cheap, allocation-free and safe to call from the UI thread every frame (or from any
/// thread). Calls only hand state to the audio thread, which schedules tones sample-accurately: a beep
/// is heard a constant ~60 ms after <see cref="QrsBeep"/>, alarm pulses are timed in samples.
/// With no audio device the instance is a silent no-op that keeps retrying the device every second.
/// </para>
/// </summary>
public sealed class MonitorAudio : IDisposable
{
    private readonly ToneControl _control = new();
    private readonly MonitorBeeper _beeper;
    private volatile bool _disposed;

    public MonitorAudio()
    {
        _beeper = new MonitorBeeper(_control);
    }

    /// <summary>Alarm tone volume, 0..1 (linear amplitude; 1 = 0.55 full scale). Default 0.5.</summary>
    public double AlarmVolume
    {
        get => _control.AlarmVolume;
        set => _control.AlarmVolume = value;
    }

    /// <summary>QRS tone volume, 0..1 (linear amplitude; 1 = 0.37 full scale). Default 0.3.</summary>
    public double QrsVolume
    {
        get => _control.QrsVolume;
        set => _control.QrsVolume = value;
    }

    /// <summary>
    /// Plays the 30 Hz, -30 dBFS keep-alive tone continuously so Bluetooth / power-saving endpoints do
    /// not suspend and drop short beeps. Default on; switching it fades over ~10 ms.
    /// </summary>
    public bool KeepAliveEnabled
    {
        get => _control.KeepAlive;
        set => _control.KeepAlive = value;
    }

    /// <summary>True while an output device stream is running (diagnostics / settings page).</summary>
    public bool IsOutputActive => _beeper.IsActive;

    /// <summary>
    /// Short QRS tone for one detected beat. Pitch follows <paramref name="spo2"/> (880 Hz at 100 %,
    /// one octave lower per 30 %; NaN or &lt;= 0 = unmodulated 880 Hz). Ventricular and paced beats use
    /// the same tone, as on IntelliVue. Nothing is queued while <see cref="QrsVolume"/> is 0.
    /// </summary>
    public void QrsBeep(double spo2, BeatKind kind)
    {
        if (_disposed || _control.QrsVolume <= 0.0) return;
        _control.Post(new ToneCommand(ToneCommandKind.Qrs, ToneSynth.QrsPitchHz(spo2), Stopwatch.GetTimestamp()));
    }

    /// <summary>
    /// Selects the continuous alarm sound: High = 10-pulse burst every 7 s, Medium = 3 pulses every
    /// 18 s, Inop = double low tone every 20 s, null = silence. Re-sending the current priority is a
    /// no-op; a different one restarts from its first pulse after a 15 ms fade of any sounding pulse.
    /// </summary>
    public void SetAlarmTone(AlarmPriority? priority)
    {
        if (_disposed) return;
        _control.Alarm = priority;
    }

    /// <summary>Settings "check sound": a 0.4 s 880 Hz tone at <see cref="AlarmVolume"/>.</summary>
    public void PlayTest()
    {
        if (_disposed) return;
        _control.Post(new ToneCommand(ToneCommandKind.Test, 0.0, Stopwatch.GetTimestamp()));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _beeper.Dispose();
    }
}
