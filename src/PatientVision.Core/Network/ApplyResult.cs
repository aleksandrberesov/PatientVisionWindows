using PatientVision.Core.Domain;

namespace PatientVision.Core.Network;

/// <summary>NIBP actions a controller can request (<c>nibp.command</c>).</summary>
public enum NbpCommandKind { Measure, Stop, Auto, Manual, Stat }

/// <summary>An NIBP request for the host's NIBP cycle simulation. Mode/interval are already in the state.</summary>
public sealed record NbpCommand(NbpCommandKind Kind, int? IntervalMinutes);

/// <summary>
/// A forced (scenario) alarm for the alarm engine: raise one, or clear one by <see cref="AlarmId"/> / <see cref="Code"/>,
/// or clear every forced alarm when both are null.
/// </summary>
public sealed record AlarmCommand(bool Raise, string? AlarmId, string? Code, string Text, AlarmPriority Priority, string? Parameter)
{
    /// <summary>The alarm as the engine stores it (raise only).</summary>
    public ActiveAlarm ToActiveAlarm(DateTime raisedAt) => new(Code ?? AlarmId ?? "CUSTOM", Text, Priority, Parameter, raisedAt);
}

/// <summary>
/// What <see cref="MonitorStateApplier.Apply(MonitorState, TcpMessage, RhythmCache, TcpDialect)"/> changed beyond plain
/// numeric fields: work the host must hand to the waveform engine, the NIBP and alarm engines, or the UI.
/// </summary>
public sealed record ApplyResult
{
    public static readonly ApplyResult None = new();

    /// <summary>Any <see cref="MonitorState"/> field was written.</summary>
    public bool StateChanged { get; init; }

    /// <summary>Load this recorded rhythm into the ECG engine (it is now <see cref="EcgState.RecordedPathology"/>).</summary>
    public RecordedRhythm? LoadRhythm { get; init; }

    /// <summary>Rhythm, leads or sweep changed: restart the sweeps / drop cached trace geometry.</summary>
    public bool ResetTraces { get; init; }

    public NbpCommand? NbpCommand { get; init; }

    public bool AlarmLimitsChanged { get; init; }

    /// <summary><see cref="MonitorSettings"/> changed (language, clock, volumes, sweep …); the host re-applies
    /// <see cref="MonitorSettings.LanguageTag"/> to <c>Strings.Current</c> and audio volumes.</summary>
    public bool SettingsChanged { get; init; }

    public AlarmCommand? ForcedAlarm { get; init; }
}
