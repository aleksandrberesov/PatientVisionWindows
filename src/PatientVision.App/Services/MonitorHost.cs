using System.Collections.Concurrent;
using System.Globalization;
using PatientVision.App.Audio;
using PatientVision.App.Rendering;
using PatientVision.Core.Alarms;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;
using PatientVision.Core.Network;
using PatientVision.Core.Simulation;
using PatientVision.Core.Waveforms;

namespace PatientVision.App.Services;

/// <summary>
/// Composition root shared by the window and the headless snapshot: owns the monitor state, the
/// waveform engine, the alarm engine, the NBP cycle, the renderer, audio and networking, and advances
/// them once per frame on the UI thread.
/// <para>Network frames arrive on thread-pool threads; they are queued and applied here, in
/// <see cref="Tick"/>, so <see cref="MonitorState"/> is only ever touched by the UI thread.</para>
/// </summary>
public sealed class MonitorHost : IDisposable
{
    private readonly WaveformEngine _waves = new();
    private readonly AlarmEngine _alarms = new();
    private readonly NbpCycle _nbp = new();
    private readonly MonitorStateApplier _applier = new();
    private readonly MonitorStatusPublisher _status = new();
    private readonly ConcurrentQueue<InboundMessage> _inbox = new();
    private readonly HashSet<string> _externalAlarms = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _externalIdToCode = new(StringComparer.Ordinal);
    private readonly HashSet<string> _announcedAlarms = new(StringComparer.Ordinal);
    private readonly HashSet<string> _alarmScratch = new(StringComparer.Ordinal);
    private readonly MonitorAudio? _audio;
    private readonly TcpTrafficLog _trafficLog = new();
    private MonitorTcpServer? _server;
    private MonitorServerStatus? _pendingServerStatus;
    private AlarmPriority? _tone;
    private DateTime? _lastNbpResult;

    /// <param name="interactive">False for the headless snapshot: no audio, no network, no alarm onset delay
    /// surprises (the snapshot shows the concept state, which has no alarms).</param>
    public MonitorHost(bool interactive = false)
    {
        Interactive = interactive;
        State.Settings.LanguageTag = Strings.Current;
        if (interactive)
        {
            // The snapshot always shows the concept defaults; only the live monitor restores settings.
            Prefs = new AppPrefs();
            AppPrefs.LoadInto(State, Prefs);
        }
        _waves.Beat += OnBeat;
        if (interactive)
        {
            try
            {
                _audio = new MonitorAudio();
            }
            catch
            {
                // Audio is optional; MonitorAudio already degrades to a no-op without a device.
            }
        }
        _lastNbpResult = State.Nbp.LastMeasured;
    }

    public bool Interactive { get; }

    public MonitorState State { get; } = new();

    public MonitorRenderer Renderer { get; } = new();

    /// <summary>Persisted settings (interactive monitor only).</summary>
    public AppPrefs? Prefs { get; }

    /// <summary>One traffic log for the whole process, kept across server restarts.</summary>
    public TcpTrafficLog TrafficLog => _trafficLog;

    public MonitorTcpServer? Server => _server;

    public MonitorAudio? Audio => _audio;

    /// <summary>Simulation + animation clock in seconds.</summary>
    public double Time { get; private set; }

    /// <summary>A SmartKey asks for the Main Setup dialog; the argument is the section to open (null = default).</summary>
    public event Action<string?>? SetupRequested;

    /// <summary>The traffic log window was requested.</summary>
    public event Action? TrafficLogRequested;

    /// <summary>Starts (or restarts) the monitor server with the given options. Never throws: a port
    /// that cannot be bound is reported in the returned status.</summary>
    public MonitorServerStatus StartServer(MonitorServerOptions options)
    {
        StopServer();
        var server = new MonitorTcpServer(options, _trafficLog);
        server.StatusProvider = () => _status.Current;
        server.MessageReceived += m => _inbox.Enqueue(m);
        server.StatusChanged += s => Volatile.Write(ref _pendingServerStatus, s);
        _server = server;
        var status = server.Start();
        status.ApplyTo(State.Link);
        return status;
    }

    public void StopServer()
    {
        var server = _server;
        if (server == null) return;
        _server = null;
        try
        {
            server.Dispose();
        }
        catch
        {
        }
        State.Link.Listening = false;
        State.Link.ConnectedClients = 0;
    }

    public string DescribeServer() => _server?.Status.Describe() ?? Strings.S("net_server_stopped", "Server stopped");

    public void Tick(double dt)
    {
        dt = Math.Clamp(dt, 0, 0.25);
        Time += dt;
        var now = DateTime.Now;

        DrainNetwork(now);

        if (State.Settings.Running) _waves.Advance(dt, State);

        // A recorded rhythm (CardioSimulator) carries its own rate: show what the recording beats at.
        if (State.Ecg.Rhythm == EcgRhythm.Recorded && _waves.MeasuredHeartRate is double measured)
        {
            State.Ecg.HeartRate = Math.Round(measured);
            State.Spo2.PulseRate = State.Ecg.HeartRate;
        }

        _applier.ExpireCpr(State, now);
        _nbp.Tick(State, dt, now);
        _alarms.Evaluate(State, dt, now);
        UpdateAudio();
        Renderer.Update(dt, _waves, State);
        _status.Tick(State, dt);
        PublishEvents(now);
    }

    public void OnSmartKey(SmartKey key)
    {
        var now = DateTime.Now;
        switch (key)
        {
            case SmartKey.Standby:
                State.Settings.Standby = !State.Settings.Standby;
                break;
            case SmartKey.NbpStartStop:
                _nbp.StartStop(State, now);
                break;
            case SmartKey.ZeroIbp:
                State.Abp.Zeroed = true;
                State.Pap.Zeroed = true;
                break;
            case SmartKey.MarkEvent:
                Broadcast(new TcpMessage.MonitorEventMessage { Kind = "user_action", Code = "mark_event", Datetime = Iso(now) });
                break;
            case SmartKey.AlarmsReset:
                _alarms.AlarmsReset(State, now);
                break;
            case SmartKey.AudioPause:
                _alarms.ToggleAudioPause(State);
                break;
            case SmartKey.PrivacyMode:
                State.Settings.PrivacyMode = !State.Settings.PrivacyMode;
                break;
            case SmartKey.ReLearn:
                Renderer.ResetTraces();
                break;
            case SmartKey.DrugCalc:
                SetupRequested?.Invoke(SetupSections.Simulation);
                break;
            case SmartKey.ScreenSetup:
                SetupRequested?.Invoke(SetupSections.Display);
                break;
            case SmartKey.Review:
                TrafficLogRequested?.Invoke();
                break;
            case SmartKey.VolumeSetup:
                SetupRequested?.Invoke(SetupSections.Sound);
                break;
            case SmartKey.AlarmSetup:
                SetupRequested?.Invoke(SetupSections.Alarms);
                break;
            case SmartKey.Menu:
                SetupRequested?.Invoke(null);
                break;
        }

        if (key != SmartKey.MarkEvent)
            Broadcast(new TcpMessage.MonitorEventMessage { Kind = "user_action", Code = KeyCode(key), Datetime = Iso(now) });
    }

    public void ToggleFreeze() => State.Settings.Frozen = !State.Settings.Frozen;

    public void ApplyPreset(string id)
    {
        if (SimulationPresets.TryApply(State, id)) Renderer.ResetTraces();
    }

    public void NbpStartStop() => _nbp.StartStop(State, DateTime.Now);

    public void SetNbpMode(NbpMode mode, int interval) => _nbp.SetMode(State, mode, interval, DateTime.Now);

    public void PlayTestSound() => _audio?.PlayTest();

    public void Dispose()
    {
        StopServer();
        _audio?.Dispose();
        Renderer.Dispose();
    }

    private void DrainNetwork(DateTime now)
    {
        var status = Interlocked.Exchange(ref _pendingServerStatus, null);
        status?.ApplyTo(State.Link);

        // Bounded per frame so a flood of frames can never stall rendering.
        for (var i = 0; i < 256 && _inbox.TryDequeue(out var inbound); i++)
        {
            // A bad frame may cost one message, never the monitor.
            try
            {
                Handle(_applier.Apply(State, inbound, _server?.Cache ?? EmptyCache), now);
            }
            catch (Exception ex)
            {
                _trafficLog.RecordEvent(TcpTrafficEvent.None, $"{inbound.Message.Type} not applied: {ex.Message}", isError: true);
            }
        }
    }

    private void Handle(ApplyResult result, DateTime now)
    {
        if (result.LoadRhythm is { } rhythm)
        {
            var leads = new Dictionary<string, int[]>(rhythm.Leads.Count);
            foreach (var (lead, samples) in rhythm.Leads) leads[EcgLeads.ToToken(lead)] = samples;
            try
            {
                _waves.LoadRecordedRhythm(rhythm.Pathology, rhythm.SampleRate, leads);
            }
            catch (Exception ex)
            {
                _trafficLog.RecordEvent(TcpTrafficEvent.None, $"rhythm '{rhythm.Pathology}' rejected: {ex.Message}", isError: true);
            }
        }

        if (result.ResetTraces) Renderer.ResetTraces();

        if (result.NbpCommand is { } nbp)
        {
            switch (nbp.Kind)
            {
                case NbpCommandKind.Measure when !State.Nbp.Measuring:
                case NbpCommandKind.Stop when State.Nbp.Measuring:
                    _nbp.StartStop(State, now);
                    break;
                case NbpCommandKind.Auto:
                    _nbp.SetMode(State, NbpMode.Auto, nbp.IntervalMinutes, now);
                    break;
                case NbpCommandKind.Manual:
                    _nbp.SetMode(State, NbpMode.Manual, nbp.IntervalMinutes, now);
                    break;
                case NbpCommandKind.Stat:
                    _nbp.SetMode(State, NbpMode.Stat, nbp.IntervalMinutes, now);
                    break;
            }
        }

        if (result.SettingsChanged) Strings.Current = State.Settings.LanguageTag;

        if (result.ForcedAlarm is { } alarm)
        {
            if (alarm.Raise)
            {
                var code = alarm.Code ?? alarm.AlarmId ?? "CUSTOM";
                _alarms.RaiseExternal(code, alarm.Text, alarm.Priority, alarm.Parameter, now);
                _externalAlarms.Add(code);
                if (alarm.AlarmId != null) _externalIdToCode[alarm.AlarmId] = code;
            }
            else if (alarm.AlarmId != null || alarm.Code != null)
            {
                // A clear may name the alarm by the alarm_id it was raised with, or by its code.
                var code = alarm.AlarmId != null && _externalIdToCode.Remove(alarm.AlarmId, out var mapped)
                    ? mapped
                    : alarm.Code ?? alarm.AlarmId!;
                _alarms.ClearExternal(code);
                _externalAlarms.Remove(code);
            }
            else
            {
                foreach (var c in _externalAlarms) _alarms.ClearExternal(c);
                _externalAlarms.Clear();
                _externalIdToCode.Clear();
            }
        }
    }

    private void OnBeat(BeatEvent beat)
    {
        if (_audio == null) return;
        var s = State.Settings;
        if (!s.QrsToneEnabled || s.Standby || !s.Running || State.Ecg.LeadsOff) return;
        _audio.QrsBeep(State.Spo2.SensorOff ? double.NaN : State.Spo2.Spo2, beat.Kind);
    }

    private void UpdateAudio()
    {
        if (_audio == null) return;
        _audio.QrsVolume = Math.Clamp(State.Settings.QrsVolume / 10.0, 0, 1);
        _audio.AlarmVolume = Math.Clamp(State.Settings.AlarmVolume / 10.0, 0.1, 1);
        var tone = State.Settings.Standby ? null : _alarms.AudibleTone(State);
        if (tone == _tone) return;
        _tone = tone;
        _audio.SetAlarmTone(tone);
    }

    /// <summary>Pushes alarm and NBP events to controllers that subscribed with hello{capabilities:[events]}.</summary>
    private void PublishEvents(DateTime now)
    {
        if (_server == null) return;

        _alarmScratch.Clear();
        foreach (var a in State.Alarms)
        {
            _alarmScratch.Add(a.Code);
            if (_announcedAlarms.Add(a.Code))
                Broadcast(new TcpMessage.MonitorEventMessage
                {
                    Kind = "alarm_raised", Code = a.Code, Text = a.Text, Priority = PriorityName(a.Priority),
                    Parameter = a.Parameter, Datetime = Iso(now),
                });
        }
        if (_announcedAlarms.Count != _alarmScratch.Count)
        {
            foreach (var code in _announcedAlarms)
                if (!_alarmScratch.Contains(code))
                    Broadcast(new TcpMessage.MonitorEventMessage { Kind = "alarm_cleared", Code = code, Datetime = Iso(now) });
            _announcedAlarms.IntersectWith(_alarmScratch);
        }

        if (State.Nbp.LastMeasured != _lastNbpResult && !State.Nbp.Measuring)
        {
            _lastNbpResult = State.Nbp.LastMeasured;
            var nbp = State.Nbp;
            var ok = double.IsFinite(nbp.Systolic) && double.IsFinite(nbp.Diastolic);
            Broadcast(new TcpMessage.MonitorEventMessage
            {
                Kind = "nibp_result",
                Code = ok ? null : AlarmCodes.NbpFailed,
                Text = ok ? string.Create(CultureInfo.InvariantCulture, $"{nbp.Systolic:0}/{nbp.Diastolic:0} ({nbp.MeanOrComputed:0})") : "-?-",
                Value = ok ? nbp.Systolic : null,
                Datetime = Iso(now),
            });
        }
    }

    private void Broadcast(TcpMessage.MonitorEventMessage message)
    {
        try
        {
            _server?.Broadcast(message);
        }
        catch
        {
            // Event pushes are best effort.
        }
    }

    private static readonly RhythmCache EmptyCache = new(1);

    private static string Iso(DateTime t) => t.ToString("yyyy-MM-ddTHH:mm:ss.fffK", CultureInfo.InvariantCulture);

    private static string PriorityName(AlarmPriority p) => p switch
    {
        AlarmPriority.High => "high",
        AlarmPriority.Medium => "medium",
        _ => "inop",
    };

    private static string KeyCode(SmartKey key) => key switch
    {
        SmartKey.NbpStartStop => "nbp_start_stop",
        SmartKey.DrugCalc => "drug_calc",
        SmartKey.ZeroIbp => "zero_ibp",
        SmartKey.MarkEvent => "mark_event",
        SmartKey.ScreenSetup => "screen_setup",
        SmartKey.AlarmsReset => "alarms_reset",
        SmartKey.AudioPause => "audio_pause",
        SmartKey.PrivacyMode => "privacy_mode",
        SmartKey.VolumeSetup => "volume_setup",
        SmartKey.AlarmSetup => "alarm_setup",
        SmartKey.ReLearn => "relearn",
        _ => key.ToString().ToLowerInvariant(),
    };
}

/// <summary>Main Setup section ids shared by the SmartKeys and the setup dialog.</summary>
public static class SetupSections
{
    public const string Patient = "patient";
    public const string Simulation = "simulation";
    public const string Alarms = "alarms";
    public const string Display = "display";
    public const string Sound = "sound";
    public const string Network = "network";
    public const string About = "about";
}
