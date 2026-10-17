using PatientVision.Core.Domain;

namespace PatientVision.Core.Network;

/// <summary>
/// Immutable picture of what the monitor shows, used to answer <c>monitor_status_request</c> and
/// <c>battery_request</c> from network threads. Built from <see cref="MonitorState"/> on the UI thread
/// (see <see cref="MonitorStatusPublisher"/>).
/// </summary>
public sealed record MonitorStatusSnapshot
{
    public static readonly MonitorStatusSnapshot Default = new();

    public bool Running { get; init; } = true;
    public double Hr { get; init; } = 60;
    public double Spo2 { get; init; } = 98;
    public EcgRhythm Rhythm { get; init; } = EcgRhythm.Sinus;
    public string? RecordedPathology { get; init; }
    public IReadOnlyList<TcpMessage.AlarmInfo> Alarms { get; init; } = Array.Empty<TcpMessage.AlarmInfo>();
    public AlarmAudioState Audio { get; init; } = AlarmAudioState.Normal;
    public bool NbpBusy { get; init; }
    public int BatteryPercent { get; init; } = 100;
    public bool Frozen { get; init; }
    public bool Standby { get; init; }

    public static MonitorStatusSnapshot FromState(MonitorState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var alarms = new TcpMessage.AlarmInfo[state.Alarms.Count];
        for (var i = 0; i < alarms.Length; i++)
        {
            var a = state.Alarms[i];
            alarms[i] = new TcpMessage.AlarmInfo(a.Code, a.Text, WireNames.Priority(a.Priority), a.Parameter, a.Acknowledged);
        }
        return new MonitorStatusSnapshot
        {
            Running = state.Settings.Running,
            Hr = state.Ecg.HeartRate,
            Spo2 = state.Spo2.Spo2,
            Rhythm = state.Ecg.Rhythm,
            RecordedPathology = state.Ecg.Rhythm == EcgRhythm.Recorded ? state.Ecg.RecordedPathology : null,
            Alarms = alarms,
            Audio = state.AlarmAudio,
            NbpBusy = state.Nbp.Measuring,
            BatteryPercent = state.Link.BatteryPercent,
            Frozen = state.Settings.Frozen,
            Standby = state.Settings.Standby,
        };
    }

    /// <summary>The <c>monitor_status</c> reply for request <paramref name="id"/>.</summary>
    public TcpMessage.MonitorStatusMessage ToMessage(string? id, int clients) => new()
    {
        Id = id,
        Running = Running,
        Hr = Math.Round(Hr),
        Spo2 = Math.Round(Spo2),
        Rhythm = WireNames.Rhythm(Rhythm),
        RecordedPathology = RecordedPathology,
        Alarms = Alarms,
        Audio = WireNames.Audio(Audio),
        Silenced = Audio != AlarmAudioState.Normal,
        NbpBusy = NbpBusy,
        Battery = BatteryPercent,
        Frozen = Frozen,
        Standby = Standby,
        Clients = clients,
    };
}

/// <summary>
/// Republishes a <see cref="MonitorStatusSnapshot"/> a few times per second so network threads can read it without
/// touching the UI-owned <see cref="MonitorState"/>. Call <see cref="Tick"/> from the frame loop; hand
/// <c>() =&gt; publisher.Current</c> to <see cref="MonitorTcpServer.StatusProvider"/>.
/// </summary>
public sealed class MonitorStatusPublisher
{
    private MonitorStatusSnapshot _current = MonitorStatusSnapshot.Default;
    private double _sinceLast = double.MaxValue;

    /// <summary>Seconds between snapshots (allocation happens only then, not every frame).</summary>
    public double IntervalSeconds { get; init; } = 0.25;

    /// <summary>The latest snapshot; safe to read from any thread.</summary>
    public MonitorStatusSnapshot Current => Volatile.Read(ref _current);

    /// <summary>UI thread, once per frame.</summary>
    public void Tick(MonitorState state, double dt)
    {
        _sinceLast += dt;
        if (_sinceLast < IntervalSeconds) return;
        Publish(state);
    }

    /// <summary>UI thread: publish immediately (e.g. right after applying a network message).</summary>
    public void Publish(MonitorState state)
    {
        _sinceLast = 0;
        Volatile.Write(ref _current, MonitorStatusSnapshot.FromState(state));
    }
}
