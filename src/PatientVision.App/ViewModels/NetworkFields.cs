using System.Net;
using PatientVision.App.Services;
using PatientVision.Core.Localization;

namespace PatientVision.App.ViewModels;

/// <summary>Editors of the TCP server settings; they read and write <see cref="AppPrefs"/>, not the monitor state.</summary>
public static class NetworkFields
{
    private static readonly NumberSpec PortSpec = new(0, 65535, 1);

    public static TextField Ports() =>
        new(Strings.S("net_setup_ports", "Listening ports"),
            c => AppPrefs.FormatPorts(c.Prefs.ListenPorts),
            (c, v) => { if (AppPrefs.TryParsePorts(v, out var ports)) c.Prefs.ListenPorts = ports; })
        {
            Change = SetupChange.Network,
            MaxLength = 64,
            Placeholder = "5001, 5002, 8080",
            Hint = Strings.S("net_setup_ports_hint", "Comma-separated, 1-65535. Every port accepts every protocol dialect."),
            Validate = t => AppPrefs.TryParsePorts(t, out _) ? null : Strings.S("net_setup_ports_invalid", "Enter one or more port numbers 1-65535"),
        };

    public static TextField BindAddress() =>
        new(Strings.S("net_setup_bind", "Bind address"),
            c => c.Prefs.BindAddress,
            (c, v) => c.Prefs.BindAddress = v)
        {
            Change = SetupChange.Network,
            MaxLength = 45,
            Placeholder = AppPrefs.DefaultBindAddress,
            Hint = Strings.S("net_setup_bind_hint", "0.0.0.0 = all network interfaces, 127.0.0.1 = this computer only"),
            Validate = t => t.Length == 0 || IPAddress.TryParse(t, out _) ? null : Strings.S("net_setup_bind_invalid", "Enter an IP address"),
        };

    public static ToggleField AutoStart() =>
        new(Strings.S("net_setup_autostart", "Start server with the monitor"),
            c => c.Prefs.AutoStartServer,
            (c, v) => c.Prefs.AutoStartServer = v)
        {
            // Only read at the next launch: changing it must not restart the server and drop controllers.
            Change = SetupChange.None,
        };

    public static TextField UpstreamHost() =>
        new(Strings.S("net_setup_upstream_host", "Upstream host"),
            c => c.Prefs.UpstreamHost,
            (c, v) => c.Prefs.UpstreamHost = v)
        {
            Change = SetupChange.Network,
            MaxLength = 253,
            Placeholder = Strings.S("net_setup_off", "off"),
            Validate = t => t.Length == 0 || Uri.CheckHostName(t) != UriHostNameType.Unknown ? null : Strings.S("net_setup_host_invalid", "Enter a host name or IP address"),
        };

    public static NumberField UpstreamPort() =>
        new(Strings.S("net_setup_upstream_port", "Upstream port"), PortSpec, string.Empty,
            c => c.Prefs.UpstreamPort, (c, v) => c.Prefs.UpstreamPort = (int)(v ?? 0))
        {
            Change = SetupChange.Network,
        };

    public static NumberField RelayPort() =>
        new(Strings.S("net_setup_relay_port", "Relay port"), PortSpec, string.Empty,
            c => c.Prefs.RelayPort, (c, v) => c.Prefs.RelayPort = (int)(v ?? 0))
        {
            Change = SetupChange.Network,
            Hint = Strings.S("net_setup_relay_port_hint", "0 = relay off"),
        };
}
