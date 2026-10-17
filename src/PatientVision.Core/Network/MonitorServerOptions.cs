using System.Net;

namespace PatientVision.Core.Network;

/// <summary>Configuration of <see cref="MonitorTcpServer"/>. Defaults match docs/protocol/tcp-protocol.md §1.</summary>
public sealed class MonitorServerOptions
{
    /// <summary>
    /// Default listening ports: 5001 (ServerConsole / EcgEmulator ECG port), 5002 (ServerConsole patient port),
    /// 8080 (the default target of CardioSimulator and NeoCryBaby). Every port accepts every dialect.
    /// </summary>
    public static readonly IReadOnlyList<int> DefaultPorts = new[] { 5001, 5002, 8080 };

    public const long DefaultMaxLineBytes = 64L * 1024 * 1024;
    public const long DefaultMaxUploadBytes = 100L * 1024 * 1024;

    public IReadOnlyList<int> Ports { get; init; } = DefaultPorts;

    public IPAddress BindAddress { get; init; } = IPAddress.Any;

    /// <summary>A line longer than this without a newline drops the connection (TemplateTCPServer rule).</summary>
    public long MaxLineBytes { get; init; } = DefaultMaxLineBytes;

    /// <summary>An <c>upload</c> announcing more bytes than this closes the session without an ack.</summary>
    public long MaxUploadBytes { get; init; } = DefaultMaxUploadBytes;

    /// <summary>A reply that cannot be written within this time closes the session (the peer stopped reading).</summary>
    public TimeSpan WriteTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Relay mode: upstream server that clients of <see cref="RelayPort"/> are forwarded to.</summary>
    public string? UpstreamHost { get; init; }

    public int UpstreamPort { get; init; }

    /// <summary>
    /// Relay mode: a client connecting here is forwarded byte-for-byte to <see cref="UpstreamHost"/>:<see cref="UpstreamPort"/>.
    /// If the port is also in <see cref="Ports"/>, the relay takes it over.
    /// </summary>
    public int? RelayPort { get; init; }

    public TimeSpan UpstreamConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Sent in <c>welcome.app</c> / <c>welcome.version</c>.</summary>
    public string AppName { get; init; } = "PatientVision";

    public string AppVersion { get; init; } =
        typeof(MonitorServerOptions).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    /// <summary>True when relay mode is configured completely.</summary>
    public bool RelayEnabled => RelayPort is > 0 && !string.IsNullOrWhiteSpace(UpstreamHost) && UpstreamPort is > 0 and < 65536;
}
