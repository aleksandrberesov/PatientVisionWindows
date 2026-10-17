namespace PatientVision.Core.Network;

/// <summary>
/// A decoded frame a client sent to PatientVision, as raised by <see cref="MonitorTcpServer.MessageReceived"/>.
/// <see cref="Dialect"/> is the session's dialect after this frame. <see cref="Relayed"/> frames were tapped on
/// their way to the upstream server (PatientVision did not answer them).
/// </summary>
public sealed record InboundMessage(int SessionId, TcpDialect Dialect, TcpMessage Message, string Peer)
{
    /// <summary>The local port the client connected to.</summary>
    public int LocalPort { get; init; }

    public bool Relayed { get; init; }

    public DateTimeOffset ReceivedAt { get; init; } = DateTimeOffset.Now;
}
