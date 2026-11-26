namespace PatientVision.Core.Network;

/// <summary>Which client family a session speaks; decides the reply rules (docs/protocol/tcp-protocol.md §4).</summary>
public enum TcpDialect
{
    /// <summary>No decisive frame yet (only <c>stop</c>, <c>ack</c> or unknown types so far).</summary>
    Unknown,

    /// <summary>CardioSimulator ECG dialect: strict "exactly one verdict" reply table, nothing unsolicited.</summary>
    Ecg,

    /// <summary>NeoCryBaby patient-state dialect: acks only when an id is present.</summary>
    Patient,

    /// <summary>PatientVision extensions (pv-1).</summary>
    PatientVision,
}

/// <summary>
/// Per-session dialect detection. The first decisive frame locks the session's dialect for its lifetime:
/// <c>time</c>/<c>query</c>/<c>rhythm</c>/<c>upload</c>/<c>points</c> or a <c>start</c> with <c>params.pathology</c> or
/// <c>sampleRate</c> → ECG; <c>vitals</c>/<c>clinical_state</c>/<c>monitor_config</c>/<c>cpr</c>/<c>event</c>/
/// <c>battery_request</c>/<c>sensors_request</c>/<c>labor_state</c>/<c>actions_request</c> or any other <c>start</c> → Patient;
/// a PatientVision type → PatientVision.
/// <c>stop</c>, <c>ack</c> and unknown types are neutral.
/// </summary>
public static class DialectDetector
{
    public static TcpDialect Classify(TcpMessage message) => message switch
    {
        TcpMessage.TimeMessage or TcpMessage.QueryCommand or TcpMessage.RhythmMessage
            or TcpMessage.UploadMessage or TcpMessage.PointsMessage => TcpDialect.Ecg,
        TcpMessage.StartCommand start => start.IsEcgStart ? TcpDialect.Ecg : TcpDialect.Patient,
        TcpMessage.VitalsMessage or TcpMessage.ClinicalStateMessage or TcpMessage.MonitorConfigMessage
            or TcpMessage.CprMessage or TcpMessage.EventMessage or TcpMessage.BatteryRequestCommand
            or TcpMessage.SensorsRequestCommand or TcpMessage.LaborStateMessage
            or TcpMessage.ActionsRequestCommand => TcpDialect.Patient,
        TcpMessage.HelloMessage or TcpMessage.PingMessage or TcpMessage.PatientInfoMessage
            or TcpMessage.ParametersMessage or TcpMessage.AlarmLimitsMessage or TcpMessage.AlarmMessage
            or TcpMessage.NibpMessage or TcpMessage.MonitorSettingsMessage or TcpMessage.MonitorStatusRequest
            => TcpDialect.PatientVision,
        _ => TcpDialect.Unknown,
    };

    /// <summary>The session's dialect after <paramref name="message"/>: unchanged once locked.</summary>
    public static TcpDialect Update(TcpDialect current, TcpMessage message) =>
        current != TcpDialect.Unknown ? current : Classify(message);
}
