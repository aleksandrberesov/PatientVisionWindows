using System.Globalization;
using Microsoft.UI.Xaml.Media;
using PatientVision.Core.Localization;
using PatientVision.Core.Network;

namespace PatientVision.App.Views;

/// <summary>
/// Immutable display row of <see cref="TrafficLogView"/>'s virtualized list: one <see cref="TcpTrafficEntry"/>
/// pre-formatted for the compiled x:Bind item template (port of CardioSimulator's ServerTrafficRow). Localized
/// cells are captured at construction, so after a language switch the view re-creates its rows. Built on the
/// UI thread only (rows hold brushes).
/// </summary>
public sealed class TrafficLogRow
{
    private static SolidColorBrush? _sentBrush;
    private static SolidColorBrush? _receivedBrush;
    private static SolidColorBrush? _eventBrush;
    private static SolidColorBrush? _errorBrush;

    public TrafficLogRow(TcpTrafficEntry entry)
    {
        Entry = entry;
        TimeText = entry.Timestamp.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        DirectionGlyph = entry.Direction switch
        {
            TcpTrafficDirection.Outgoing => "→",
            TcpTrafficDirection.Incoming => "←",
            _ => "•",
        };
        DirectionTooltip = DirectionLabel(entry.Direction);
        TypeText = TypeLabel(entry);
        Summary = entry.Summary ?? string.Empty;
        // Events carry no bytes on the wire, so their size cell stays blank rather than reading "0 B".
        SizeText = entry.Direction == TcpTrafficDirection.Event ? string.Empty : TcpTrafficLog.FormatBytes(entry.ByteCount);
        AccentBrush = AccentBrushFor(entry);
    }

    public TcpTrafficEntry Entry { get; }

    public long Sequence => Entry.Sequence;

    /// <summary>Local wall-clock time, HH:mm:ss.fff.</summary>
    public string TimeText { get; }

    /// <summary>→ monitor to client, ← client to monitor, • connection event.</summary>
    public string DirectionGlyph { get; }

    public string DirectionTooltip { get; }

    /// <summary>The wire token (<c>vitals</c>, <c>ack</c>, ...), or the localized event name for events.</summary>
    public string TypeText { get; }

    public string Summary { get; }

    public string SizeText { get; }

    /// <summary>Blue sent, green received, grey event, red for any error.</summary>
    public Brush AccentBrush { get; }

    /// <summary>Case-insensitive match over the wire token, the localized type, the summary and the correlation id.</summary>
    public bool MatchesSearch(string query) =>
        string.IsNullOrEmpty(query)
        || (Entry.Kind?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
        || TypeText.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Summary.Contains(query, StringComparison.OrdinalIgnoreCase)
        || (Entry.CorrelationId?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>What a screen reader announces for the list item and what a text copy yields.</summary>
    public override string ToString() => $"{TimeText} {DirectionTooltip} {TypeText} {Summary} {SizeText}".Trim();

    /// <summary>Server perspective: Outgoing = written by the monitor, Incoming = sent by a client.</summary>
    public static string DirectionLabel(TcpTrafficDirection direction) => direction switch
    {
        TcpTrafficDirection.Outgoing => Strings.S("log_dir_sent", "Monitor → client"),
        TcpTrafficDirection.Incoming => Strings.S("log_dir_received", "Client → monitor"),
        _ => Strings.S("log_dir_event", "Connection event"),
    };

    public static string EventName(TcpTrafficEvent e) => e switch
    {
        TcpTrafficEvent.Connecting => Strings.S("log_event_connecting", "Connecting"),
        TcpTrafficEvent.Connected => Strings.S("log_event_connected", "Connected"),
        TcpTrafficEvent.ConnectFailed => Strings.S("log_event_connect_failed", "Connection failed"),
        TcpTrafficEvent.Disconnected => Strings.S("log_event_disconnected", "Disconnected"),
        TcpTrafficEvent.UserDisconnect => Strings.S("log_event_user_disconnect", "Closed by the monitor"),
        TcpTrafficEvent.SendFailed => Strings.S("log_event_send_failed", "Send failed"),
        TcpTrafficEvent.ReplyTimeout => Strings.S("log_event_reply_timeout", "No reply (timeout)"),
        TcpTrafficEvent.ReceiveOverflow => Strings.S("log_event_receive_overflow", "Receive overflow"),
        TcpTrafficEvent.NotSent => Strings.S("log_event_not_sent", "Not sent"),
        TcpTrafficEvent.Listening => Strings.S("log_event_listening", "Listening"),
        _ => string.Empty,
    };

    private static SolidColorBrush AccentBrushFor(TcpTrafficEntry entry)
    {
        if (entry.IsError) return _errorBrush ??= new SolidColorBrush(MonitorDialogTheme.ErrorColor);
        return entry.Direction switch
        {
            TcpTrafficDirection.Outgoing => _sentBrush ??= new SolidColorBrush(MonitorDialogTheme.BlueColor),
            TcpTrafficDirection.Incoming => _receivedBrush ??= new SolidColorBrush(MonitorDialogTheme.ReceivedColor),
            _ => _eventBrush ??= new SolidColorBrush(MonitorDialogTheme.TextSecondaryColor),
        };
    }

    private static string TypeLabel(TcpTrafficEntry entry)
    {
        if (entry.Direction != TcpTrafficDirection.Event) return entry.Kind ?? string.Empty;
        var name = EventName(entry.Event);
        return string.IsNullOrEmpty(name) ? entry.Kind ?? string.Empty : name;
    }
}
