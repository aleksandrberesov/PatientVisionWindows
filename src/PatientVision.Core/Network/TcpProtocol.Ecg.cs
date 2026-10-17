using System.Text.Json;
using static PatientVision.Core.Network.JsonFields;

namespace PatientVision.Core.Network;

// CardioSimulator ECG dialect + the shared start/stop/ack frames. Key order follows CardioSimulator's encoder.
public static partial class TcpProtocol
{
    private static bool WriteEcg(Utf8JsonWriter w, TcpMessage message)
    {
        switch (message)
        {
            case TcpMessage.StartCommand start:
                Opt(w, "sampleRate", start.SampleRate);
                Opt(w, "intervalMs", start.IntervalMs);
                if (start.Params.Count > 0)
                {
                    w.WriteStartObject("params");
                    foreach (var (k, v) in start.Params) w.WriteString(k, v);
                    w.WriteEndObject();
                }
                return true;
            case TcpMessage.StopCommand:
                return true;
            case TcpMessage.QueryCommand query:
                w.WriteString("pathology", query.Pathology);
                Opt(w, "revision", query.Revision);
                Opt(w, "hash", query.Hash);
                return true;
            case TcpMessage.RhythmMessage rhythm:
                w.WriteString("pathology", rhythm.Pathology);
                Opt(w, "revision", rhythm.Revision);
                Opt(w, "sampleRate", rhythm.SampleRate);
                w.WriteStartObject("leads");
                foreach (var lead in EcgLeads.All)
                {
                    if (!rhythm.Leads.TryGetValue(lead, out var samples) || samples is null) continue;
                    w.WriteStartArray(EcgLeads.ToToken(lead));
                    foreach (var s in samples) w.WriteNumberValue(s);
                    w.WriteEndArray();
                }
                w.WriteEndObject();
                return true;
            case TcpMessage.PointsMessage points:
                if (points.Lead is { } lead1) w.WriteString("lead", EcgLeads.ToToken(lead1));
                Opt(w, "identy", points.Identy);
                if (points.Offset != 0) w.WriteNumber("offset", points.Offset);
                w.WriteStartArray("values");
                foreach (var v in points.Values) w.WriteNumberValue(v);
                w.WriteEndArray();
                return true;
            case TcpMessage.UploadMessage upload:
                w.WriteString("filename", upload.Filename);
                w.WriteNumber("size", upload.Size);
                return true;
            case TcpMessage.AckMessage ack:
                Opt(w, "ok", ack.Ok);
                Opt(w, "filename", ack.Filename);
                Opt(w, "status", ack.Status);
                Opt(w, "size", ack.Size);
                Opt(w, "bytes", ack.Bytes);
                Opt(w, "message", ack.Message);
                return true;
            case TcpMessage.TimeMessage time:
                w.WriteString("datetime", time.Datetime);
                return true;
            default:
                return false;
        }
    }

    private static TcpMessage? ReadEcg(string type, JsonElement o) => type switch
    {
        TcpMessage.StartCommand.TypeName => ReadStart(o),
        TcpMessage.StopCommand.TypeName => new TcpMessage.StopCommand(),
        TcpMessage.QueryCommand.TypeName => new TcpMessage.QueryCommand
        {
            Pathology = Str(o, "pathology") ?? throw Missing("pathology"),
            Hash = Str(o, "hash"),
            Revision = Str(o, "revision"),
        },
        TcpMessage.RhythmMessage.TypeName => new TcpMessage.RhythmMessage
        {
            Pathology = Str(o, "pathology") ?? throw Missing("pathology"),
            SampleRate = Int(o, "sampleRate"),
            Revision = Str(o, "revision"),
            Leads = ReadLeads(o),
        },
        TcpMessage.TimeMessage.TypeName => new TcpMessage.TimeMessage
        {
            Datetime = Str(o, "datetime") ?? throw Missing("datetime"),
        },
        TcpMessage.PointsMessage.TypeName => new TcpMessage.PointsMessage
        {
            Lead = EcgLeads.FromToken(Str(o, "lead")),
            Identy = Str(o, "identy"),
            Offset = Int(o, "offset") ?? 0,
            Values = ReadFloats(o, "values"),
        },
        TcpMessage.UploadMessage.TypeName => new TcpMessage.UploadMessage
        {
            Filename = Str(o, "filename") ?? throw Missing("filename"),
            Size = Long(o, "size") is { } size
                ? size >= 0 ? size : throw new TcpProtocolException("Field 'size' must be non-negative")
                : throw Missing("size"),
        },
        TcpMessage.AckMessage.TypeName => new TcpMessage.AckMessage
        {
            Ok = Bool(o, "ok"),
            Status = Str(o, "status"),
            Filename = Str(o, "filename"),
            Size = Long(o, "size"),
            Bytes = Long(o, "bytes"),
            Message = Str(o, "message"),
        },
        _ => null,
    };

    private static TcpMessage.StartCommand ReadStart(JsonElement o)
    {
        var parameters = StrMap(o, "params") ?? new Dictionary<string, string>(StringComparer.Ordinal);
        // EcgEmulator / named-pipe style: pathology (and name) at the top level.
        if (!parameters.ContainsKey("pathology") && Str(o, "pathology") is { } pathology) parameters["pathology"] = pathology;
        if (!parameters.ContainsKey("name") && Str(o, "name") is { } name) parameters["name"] = name;
        return new TcpMessage.StartCommand
        {
            SampleRate = Int(o, "sampleRate"),
            IntervalMs = Int(o, "intervalMs"),
            Params = parameters,
        };
    }

    private static IReadOnlyDictionary<EcgLead, int[]> ReadLeads(JsonElement o)
    {
        if (Obj(o, "leads") is not { } leads) throw Missing("leads");
        var result = new Dictionary<EcgLead, int[]>();
        foreach (var p in leads.EnumerateObject())
        {
            // Lenient: a lead PatientVision does not know (e.g. "MLII") is skipped, not fatal for a multi-MB frame.
            if (EcgLeads.FromToken(p.Name) is not { } lead) continue;
            if (p.Value.ValueKind != JsonValueKind.Array) throw new TcpProtocolException($"Invalid samples for lead {p.Name}");
            var samples = new int[p.Value.GetArrayLength()];
            var i = 0;
            foreach (var item in p.Value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var s)) samples[i] = s;
                else samples[i] = ToInt(AsNumber(item)) ?? throw new TcpProtocolException($"Invalid sample in lead {p.Name} at index {i}");
                i++;
            }
            result[lead] = samples;
        }
        return result;
    }

    private static IReadOnlyList<float> ReadFloats(JsonElement o, string key)
    {
        if (!TryGet(o, key, out var arr) || arr.ValueKind != JsonValueKind.Array) return Array.Empty<float>();
        var result = new float[arr.GetArrayLength()];
        var i = 0;
        foreach (var item in arr.EnumerateArray())
        {
            result[i] = (float)(AsNumber(item) ?? throw new TcpProtocolException($"Invalid number in {key} at index {i}"));
            i++;
        }
        return result;
    }
}
