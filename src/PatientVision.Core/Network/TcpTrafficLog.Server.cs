using System.Buffers;
using System.Globalization;
using System.Text;

namespace PatientVision.Core.Network;

/// <summary>
/// PatientVision (server-side) additions to the CardioSimulator traffic log, kept out of the verbatim port in
/// TcpTrafficLog.cs. Perspective: <see cref="TcpTrafficDirection.Incoming"/> = a line a client sent to PatientVision
/// (or that PatientVision relayed upstream), <see cref="TcpTrafficDirection.Outgoing"/> = a line PatientVision wrote to a
/// client (a reply, a pushed event, or an upstream reply it relayed). Every summary starts with the session tag
/// (<c>#3</c>) so rows from concurrent clients can be told apart. Same guarantees as the rest of the class: never
/// throws, bounded previews, multi-MB lines are never copied past the preview cap.
/// </summary>
public sealed partial class TcpTrafficLog
{
    /// <summary>Records one decoded line received from a client. Counts one received message.</summary>
    public TcpTrafficEntry RecordIncomingFrame(string source, TcpMessage message, ReadOnlySequence<byte> line, long byteCount)
    {
        var (preview, truncated) = PreviewUtf8(line, IsBulk(message) ? MaxBulkPayloadChars : MaxPayloadChars);
        var bytes = Math.Max(0, byteCount);
        var draft = new TcpTrafficEntry
        {
            Sequence = 0,
            Timestamp = default,
            Direction = TcpTrafficDirection.Incoming,
            Kind = message is null ? "unknown" : SafeType(message),
            Summary = Tagged(source, SummarizeFrame(message!)),
            Payload = preview,
            PayloadTruncated = truncated,
            ByteCount = bytes,
            CorrelationId = message?.Id,
        };
        return Append(draft, new TcpTrafficStats(0, 0, 1, bytes, 0));
    }

    /// <summary>Records a received line that is not a valid frame (bad JSON, missing field, unknown type).
    /// Counts one received message and one error.</summary>
    public TcpTrafficEntry RecordInvalidFrame(string source, ReadOnlySequence<byte> line, long byteCount, string error, string? correlationId = null)
    {
        var (preview, truncated) = PreviewUtf8(line, MaxBulkPayloadChars);
        var bytes = Math.Max(0, byteCount);
        var draft = new TcpTrafficEntry
        {
            Sequence = 0,
            Timestamp = default,
            Direction = TcpTrafficDirection.Incoming,
            Kind = "invalid",
            Summary = Tagged(source, "dropped: " + (error ?? string.Empty)),
            Payload = preview,
            PayloadTruncated = truncated,
            ByteCount = bytes,
            IsError = true,
            CorrelationId = correlationId,
        };
        return Append(draft, new TcpTrafficStats(0, 0, 1, bytes, 1));
    }

    /// <summary>
    /// Records a line PatientVision wrote to a client. <paramref name="message"/> is null for a CardioSimulator
    /// verdict (<c>{"id","status"}</c>, no type) and for relayed upstream lines; those are classified with
    /// <see cref="ClassifyIncoming"/>, the rules the client applies to them. Counts one sent message.
    /// </summary>
    public TcpTrafficEntry RecordOutgoingLine(string source, string encodedLine, TcpMessage? message = null)
    {
        var line = encodedLine ?? string.Empty;
        var hasTerminator = line.EndsWith('\n');
        var byteCount = (long)Encoding.UTF8.GetByteCount(line) + (hasTerminator ? 0 : 1);
        var text = hasTerminator ? line[..^1] : line;
        string kind, summary;
        string? correlationId;
        if (message is null)
        {
            (kind, summary, correlationId) = ClassifyIncoming(text);
        }
        else
        {
            kind = SafeType(message);
            summary = SummarizeFrame(message);
            correlationId = message.Id;
        }
        var (preview, truncated) = Preview(text, text.Length, MaxPayloadChars);
        var draft = new TcpTrafficEntry
        {
            Sequence = 0,
            Timestamp = default,
            Direction = TcpTrafficDirection.Outgoing,
            Kind = kind,
            Summary = Tagged(source, summary),
            Payload = preview,
            PayloadTruncated = truncated,
            ByteCount = byteCount,
            CorrelationId = correlationId,
        };
        return Append(draft, new TcpTrafficStats(1, byteCount, 0, 0, 0));
    }

    /// <summary>Records a relayed upstream reply line (upstream → client), classified like a server reply.</summary>
    public TcpTrafficEntry RecordRelayedReply(string source, ReadOnlySequence<byte> line, long byteCount)
    {
        var (preview, truncated) = PreviewUtf8(line, MaxBulkPayloadChars);
        var (kind, summary, correlationId) = ClassifyIncoming(preview);
        var bytes = Math.Max(0, byteCount);
        var draft = new TcpTrafficEntry
        {
            Sequence = 0,
            Timestamp = default,
            Direction = TcpTrafficDirection.Outgoing,
            Kind = kind,
            Summary = Tagged(source, "upstream: " + summary),
            Payload = preview,
            PayloadTruncated = truncated,
            ByteCount = bytes,
            CorrelationId = correlationId,
        };
        return Append(draft, new TcpTrafficStats(1, bytes, 0, 0, 0));
    }

    /// <summary>Records the raw bytes that followed a client's <c>upload</c> header. Adds to received bytes, not messages.</summary>
    public TcpTrafficEntry RecordIncomingPayload(string source, string filename, ReadOnlySpan<byte> prefix, long totalBytes)
    {
        var (preview, truncated) = DecodePreview(prefix, MaxBulkPayloadChars);
        var total = Math.Max(totalBytes, prefix.Length);
        var draft = new TcpTrafficEntry
        {
            Sequence = 0,
            Timestamp = default,
            Direction = TcpTrafficDirection.Incoming,
            Kind = "payload",
            Summary = Tagged(source, string.Create(CultureInfo.InvariantCulture, $"payload {Token(filename)} bytes={total}")),
            Payload = preview,
            PayloadTruncated = truncated || prefix.Length < total,
            ByteCount = total,
        };
        return Append(draft, new TcpTrafficStats(0, 0, 0, total, 0));
    }

    /// <summary>
    /// <see cref="Summarize"/> for every frame type: the CardioSimulator summaries for the ECG types, compact
    /// <c>key=value</c> digests for the patient and PatientVision types. Never throws.
    /// </summary>
    public static string SummarizeFrame(TcpMessage message)
    {
        if (message is null) return string.Empty;
        try
        {
            var sb = new StringBuilder(message.Type);
            switch (message)
            {
                case TcpMessage.VitalsMessage v:
                    Kv(sb, "hr", v.HeartRate);
                    Kv(sb, "rr", v.RespRate);
                    Kv(sb, "spo2", v.Spo2);
                    if (v.BpSystolic is { } sys && v.BpDiastolic is { } dia)
                        sb.Append(CultureInfo.InvariantCulture, $" bp={sys}/{dia}");
                    Kv(sb, "etco2", v.EtCo2);
                    Kv(sb, "t", v.TempBody);
                    break;
                case TcpMessage.CprMessage c:
                    sb.Append(c.Active ? " active" : " inactive");
                    Kv(sb, "rate", c.RatePerMin);
                    break;
                case TcpMessage.EventMessage e:
                    sb.Append(' ').Append(Token(e.Category)).Append(' ').Append(Token(e.Message));
                    break;
                case TcpMessage.MonitorConfigMessage m:
                    Kv(sb, "amplitude_mv", m.EcgAmplitudeMv);
                    Kv(sb, "perfusion_index", m.PerfusionIndex);
                    Kv(sb, "capno_shape", m.CapnoWaveformShape);
                    break;
                case TcpMessage.ClinicalStateMessage s:
                    Kv(sb, "age_h", s.AgeHours);
                    Kv(sb, "weight", s.WeightKg);
                    Kv(sb, "cvp", s.Cvp);
                    Kv(sb, "CO", s.CardiacOutput);
                    Kv(sb, "peep", s.Peep);
                    Kv(sb, "tv", s.TidalVolume);
                    break;
                case TcpMessage.LaborStateMessage l:
                    Kv(sb, "seq", l.Seq);
                    Kv(sb, "hr", l.MaternalHr);
                    Kv(sb, "rr", l.MaternalRr);
                    if (l.MaternalEcgRhythm is not null) sb.Append(" rhythm=").Append(Token(l.MaternalEcgRhythm));
                    Kv(sb, "fhr", l.FetalHr);
                    break;
                case TcpMessage.ActionsRequestCommand a:
                    Kv(sb, "after", a.After);
                    break;
                case TcpMessage.HelloMessage h:
                    if (h.App is not null) sb.Append(" app=").Append(Token(h.App));
                    if (h.Protocol is not null) sb.Append(" protocol=").Append(Token(h.Protocol));
                    if (h.Capabilities.Count > 0) sb.Append(" capabilities=").Append(Token(string.Join(",", h.Capabilities)));
                    break;
                case TcpMessage.ParametersMessage p:
                    if (p.Ecg?.Hr is { } hr) Kv(sb, "hr", hr);
                    if (p.Ecg?.Rhythm is { } rhythm) sb.Append(" rhythm=").Append(Token(rhythm));
                    sb.Append(" groups=").Append(string.Join(",", ParameterGroups(p)));
                    break;
                case TcpMessage.AlarmLimitsMessage l:
                    sb.Append(' ').Append(Token(string.Join(",", l.Limits.Keys)));
                    break;
                case TcpMessage.AlarmMessage a:
                    if (a.Code is not null) sb.Append(" code=").Append(Token(a.Code));
                    if (a.Priority is not null) sb.Append(" priority=").Append(Token(a.Priority));
                    sb.Append(a.Active ? " active" : " clear");
                    break;
                case TcpMessage.NibpMessage n:
                    if (n.Command is not null) sb.Append(" command=").Append(Token(n.Command));
                    Kv(sb, "interval_min", n.IntervalMin);
                    break;
                case TcpMessage.BatteryMessage b:
                    Kv(sb, "percent", b.Percent);
                    break;
                case TcpMessage.MonitorStatusMessage st:
                    sb.Append(st.Running ? " running" : " stopped");
                    Kv(sb, "hr", st.Hr);
                    if (st.Rhythm is not null) sb.Append(" rhythm=").Append(Token(st.Rhythm));
                    Kv(sb, "alarms", st.Alarms.Count);
                    break;
                case TcpMessage.MonitorEventMessage ev:
                    sb.Append(' ').Append(Token(ev.Kind));
                    if (ev.Code is not null) sb.Append(" code=").Append(Token(ev.Code));
                    break;
                case TcpMessage.WelcomeMessage w:
                    if (w.Protocol is not null) sb.Append(" protocol=").Append(Token(w.Protocol));
                    break;
                default:
                    return Summarize(message);
            }
            return OneLine(sb.ToString(), MaxSummaryChars);
        }
        catch
        {
            return SafeType(message);
        }
    }

    private static IEnumerable<string> ParameterGroups(TcpMessage.ParametersMessage p)
    {
        if (p.Ecg is not null) yield return "ecg";
        if (p.Spo2 is not null) yield return "spo2";
        if (p.Abp is not null) yield return "abp";
        if (p.Cvp is not null) yield return "cvp";
        if (p.Pap is not null) yield return "pap";
        if (p.Paw is not null) yield return "paw";
        if (p.Flow is not null) yield return "flow";
        if (p.RespRate is not null) yield return "resp_rate";
        if (p.Co2 is not null) yield return "co2";
        if (p.Cco is not null) yield return "cco";
        if (p.Nbp is not null) yield return "nbp";
        if (p.Temp is not null) yield return "temp";
        if (p.Svo2 is not null) yield return "svo2";
        if (p.OtherBed is not null) yield return "other_bed";
    }

    private static void Kv(StringBuilder sb, string key, double? value)
    {
        if (value is { } v) sb.Append(' ').Append(key).Append('=').Append(v.ToString("0.##", CultureInfo.InvariantCulture));
    }

    private static bool IsBulk(TcpMessage message) => message is TcpMessage.RhythmMessage or TcpMessage.PointsMessage;

    private static string Tagged(string? source, string summary) =>
        string.IsNullOrEmpty(source) ? summary : OneLine(source + " " + summary, MaxSummaryChars);

    /// <summary>Bounded UTF-8 preview of a (possibly multi-segment, multi-MB) line: only a prefix is copied.</summary>
    private static (string Text, bool Truncated) PreviewUtf8(ReadOnlySequence<byte> bytes, int maxChars)
    {
        try
        {
            var take = (int)Math.Min(bytes.Length, (long)maxChars * 3 + 4);
            var rented = ArrayPool<byte>.Shared.Rent(Math.Max(1, take));
            try
            {
                bytes.Slice(0, take).CopyTo(rented);
                var (text, truncated) = DecodePreview(rented.AsSpan(0, take), maxChars);
                return (text, truncated || take < bytes.Length);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
        catch
        {
            return (string.Empty, true);
        }
    }
}
