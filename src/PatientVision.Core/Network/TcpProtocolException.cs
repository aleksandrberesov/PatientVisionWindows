namespace PatientVision.Core.Network;

/// <summary>
/// A line that is not a valid frame. Messages keep the CardioSimulator wording (<c>Invalid JSON: …</c>,
/// <c>Missing required field: …</c>, <c>Unknown message type: …</c>). <see cref="MessageType"/> and
/// <see cref="MessageId"/> are filled when the envelope itself was readable, so a server can still answer.
/// </summary>
public sealed class TcpProtocolException : Exception
{
    public TcpProtocolException(string message, Exception? cause = null) : base(message, cause) { }

    /// <summary>The frame's <c>type</c>, when it could be read.</summary>
    public string? MessageType { get; init; }

    /// <summary>The frame's <c>id</c>, when it could be read.</summary>
    public string? MessageId { get; init; }

    /// <summary>True when the JSON was fine but its <c>type</c> is not part of the protocol.</summary>
    public bool IsUnknownType { get; init; }
}
