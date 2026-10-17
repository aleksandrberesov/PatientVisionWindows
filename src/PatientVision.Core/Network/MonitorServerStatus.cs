using PatientVision.Core.Domain;
using PatientVision.Core.Localization;

namespace PatientVision.Core.Network;

/// <summary>One configured listening port. <see cref="Error"/> is set when binding failed (port busy, no rights).</summary>
public sealed record PortStatus(int Port, bool Listening, bool Relay, string? Error);

/// <summary>One connected client.</summary>
public sealed record SessionInfo(
    int Id,
    string Peer,
    int LocalPort,
    TcpDialect Dialect,
    bool Relayed,
    DateTimeOffset ConnectedAt,
    string? ClientApp);

/// <summary>Immutable snapshot raised by <see cref="MonitorTcpServer.StatusChanged"/>.</summary>
public sealed record MonitorServerStatus(bool Running, IReadOnlyList<PortStatus> Ports, IReadOnlyList<SessionInfo> Sessions)
{
    public static readonly MonitorServerStatus Stopped = new(false, Array.Empty<PortStatus>(), Array.Empty<SessionInfo>());

    /// <summary>True when at least one port is open.</summary>
    public bool Listening => Ports.Any(p => p.Listening);

    public int ConnectedClients => Sessions.Count;

    /// <summary>Mirrors the snapshot into the header model (call on the UI thread).</summary>
    public void ApplyTo(LinkStatus link)
    {
        ArgumentNullException.ThrowIfNull(link);
        link.Listening = Listening;
        link.ConnectedClients = ConnectedClients;
        if (Sessions.Count > 0) link.LastPeer = Sessions[^1].Peer;
    }

    /// <summary>One localized line for settings / tooltips, e.g. "Listening on ports 5001, 5002 · Port 8080 unavailable: … · Connected clients: 2".</summary>
    public string Describe()
    {
        if (!Running) return Strings.S("net_stopped", "Network server stopped");
        var parts = new List<string>();
        var open = Ports.Where(p => p.Listening && !p.Relay).Select(p => p.Port).ToArray();
        if (open.Length > 0) parts.Add(Strings.F("net_listening", "Listening on ports {0}", string.Join(", ", open)));
        foreach (var relay in Ports.Where(p => p.Listening && p.Relay))
        {
            parts.Add(Strings.F("net_relay", "Relay on port {0}", relay.Port));
        }
        foreach (var failed in Ports.Where(p => !p.Listening))
        {
            parts.Add(Strings.F("net_port_failed", "Port {0} unavailable: {1}", failed.Port, failed.Error ?? string.Empty));
        }
        parts.Add(Strings.F("net_clients", "Connected clients: {0}", ConnectedClients));
        return string.Join(" · ", parts);
    }

    /// <summary>Localized name of a dialect for the client list.</summary>
    public static string DialectName(TcpDialect dialect) => dialect switch
    {
        TcpDialect.Ecg => Strings.S("net_dialect_ecg", "ECG (CardioSimulator)"),
        TcpDialect.Patient => Strings.S("net_dialect_patient", "Patient (NeoCryBaby)"),
        TcpDialect.PatientVision => Strings.S("net_dialect_pv", "PatientVision"),
        _ => Strings.S("net_dialect_unknown", "Not detected yet"),
    };
}
