using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace PatientVision.Core.Network;

/// <summary>
/// Encoder / decoder for the line-delimited JSON wire format (docs/protocol/tcp-protocol.md).
/// <para>Encoder: compact, <c>type</c> first, then <c>id</c>/<c>uid</c>; optional fields with no value are omitted
/// (never <c>null</c>); non-ASCII and HTML-sensitive characters are <c>\uXXXX</c>-escaped so every frame is pure
/// ASCII (ServerConsole and the Android receiver need that).</para>
/// <para>Decoder: lenient. Unknown keys are ignored, numeric strings are accepted, a missing key equals
/// <c>null</c>, the <c>type</c> match ignores case. Errors are <see cref="TcpProtocolException"/>.</para>
/// </summary>
public static partial class TcpProtocol
{
    /// <summary>Protocol id of the PatientVision extensions, sent in <c>welcome.protocol</c>.</summary>
    public const string ProtocolVersion = "pv-1";

    /// <summary>CardioSimulator cache verdicts.</summary>
    public const string StatusOk = "ok";
    public const string StatusNoData = "no_data";

    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.Default };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>The frame as compact JSON text, without the line terminator.</summary>
    public static string Encode(TcpMessage message)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        WriteTo(buffer, message);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>The frame as UTF-8 bytes including the terminating <c>\n</c>, ready for the socket.</summary>
    public static byte[] EncodeLine(TcpMessage message)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        WriteTo(buffer, message);
        buffer.Write("\n"u8);
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Writes the frame's JSON (no terminator) into <paramref name="output"/>.</summary>
    public static void WriteTo(IBufferWriter<byte> output, TcpMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var w = new Utf8JsonWriter(output, WriterOptions);
        w.WriteStartObject();
        w.WriteString("type", message.Type);
        Opt(w, "id", message.Id);
        Opt(w, "uid", message.Uid);
        if (!WriteEcg(w, message) && !WritePatient(w, message)) WritePatientVision(w, message);
        w.WriteEndObject();
    }

    /// <summary>
    /// A CardioSimulator cache verdict / acknowledgement: <c>{"id":"…","status":"ok"|"no_data"}</c> (no <c>type</c>),
    /// or <c>{"status":…}</c> when the request had no id.
    /// </summary>
    public static string EncodeVerdict(string? id, string status)
    {
        var buffer = new ArrayBufferWriter<byte>(96);
        using (var w = new Utf8JsonWriter(buffer, WriterOptions))
        {
            w.WriteStartObject();
            Opt(w, "id", id);
            w.WriteString("status", status);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public static TcpMessage Decode(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var doc = Parse(() => JsonDocument.Parse(json, DocumentOptions));
        return FromJson(doc.RootElement);
    }

    public static TcpMessage Decode(ReadOnlyMemory<byte> utf8)
    {
        using var doc = Parse(() => JsonDocument.Parse(utf8, DocumentOptions));
        return FromJson(doc.RootElement);
    }

    /// <summary>Decodes one line straight from a pipe buffer (no string is materialized for multi-MB frames).</summary>
    public static TcpMessage Decode(ReadOnlySequence<byte> utf8)
    {
        using var doc = Parse(() => JsonDocument.Parse(utf8, DocumentOptions));
        return FromJson(doc.RootElement);
    }

    public static TcpMessage? DecodeOrNull(string json)
    {
        try
        {
            return Decode(json);
        }
        catch (TcpProtocolException)
        {
            return null;
        }
    }

    public static TcpMessage FromJson(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new TcpProtocolException("Invalid JSON: not a JSON object");
        string type;
        string? id, uid;
        try
        {
            type = JsonFields.Str(root, "type")?.Trim()
                ?? throw new TcpProtocolException("Missing required field: type") { MessageId = SafeStr(root, "id") };
            id = JsonFields.Str(root, "id");
            uid = JsonFields.Str(root, "uid");
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        {
            throw new TcpProtocolException($"Invalid JSON: {e.Message}", e);
        }
        try
        {
            var key = type.ToLowerInvariant();
            var message = ReadEcg(key, root) ?? ReadPatient(key, root) ?? ReadPatientVision(key, root)
                ?? throw new TcpProtocolException($"Unknown message type: {type}") { IsUnknownType = true };
            return message with { Id = id, Uid = uid };
        }
        catch (TcpProtocolException e)
        {
            throw new TcpProtocolException(e.Message, e.InnerException)
            {
                MessageType = type,
                MessageId = id,
                IsUnknownType = e.IsUnknownType,
            };
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        {
            throw new TcpProtocolException($"Invalid JSON: {e.Message}", e) { MessageType = type, MessageId = id };
        }
    }

    private static string? SafeStr(JsonElement o, string key)
    {
        try
        {
            return JsonFields.Str(o, key);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static JsonDocument Parse(Func<JsonDocument> parse)
    {
        try
        {
            return parse();
        }
        catch (JsonException e)
        {
            throw new TcpProtocolException($"Invalid JSON: {e.Message}", e);
        }
        catch (ArgumentException e)
        {
            throw new TcpProtocolException($"Invalid JSON: {e.Message}", e);
        }
    }

    private static TcpProtocolException Missing(string field) => new($"Missing required field: {field}");

    private static void Opt(Utf8JsonWriter w, string key, string? value)
    {
        if (value is not null) w.WriteString(key, value);
    }

    private static void Opt(Utf8JsonWriter w, string key, double? value)
    {
        if (value is { } v && double.IsFinite(v)) w.WriteNumber(key, v);
    }

    private static void Opt(Utf8JsonWriter w, string key, int? value)
    {
        if (value is { } v) w.WriteNumber(key, v);
    }

    private static void Opt(Utf8JsonWriter w, string key, long? value)
    {
        if (value is { } v) w.WriteNumber(key, v);
    }

    private static void Opt(Utf8JsonWriter w, string key, bool? value)
    {
        if (value is { } v) w.WriteBoolean(key, v);
    }

    private static void Strings(Utf8JsonWriter w, string key, IReadOnlyList<string> values)
    {
        w.WriteStartArray(key);
        foreach (var v in values) w.WriteStringValue(v);
        w.WriteEndArray();
    }
}
