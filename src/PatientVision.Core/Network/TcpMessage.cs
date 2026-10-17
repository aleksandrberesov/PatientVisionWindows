namespace PatientVision.Core.Network;

/// <summary>
/// One line-delimited JSON frame of the VLN wire protocol (docs/protocol/tcp-protocol.md). The hierarchy merges
/// the CardioSimulator ECG dialect (TcpMessage.Ecg.cs), the NeoCryBaby patient-state dialect
/// (TcpMessage.Patient.cs) and the PatientVision extensions (TcpMessage.PatientVision.cs) in one envelope.
/// Construct via object initializers, e.g. <c>new TcpMessage.StopCommand { Id = "m2" }</c>.
/// </summary>
public abstract partial record TcpMessage
{
    /// <summary>Optional correlation id, echoed back verbatim in a reply.</summary>
    public string? Id { get; init; }

    /// <summary>Optional user/session identifier (ServerConsole's session key).</summary>
    public string? Uid { get; init; }

    /// <summary>The <c>type</c> discriminator written on the wire.</summary>
    public abstract string Type { get; }
}
