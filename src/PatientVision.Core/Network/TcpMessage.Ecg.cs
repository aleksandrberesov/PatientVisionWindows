namespace PatientVision.Core.Network;

// CardioSimulator ECG dialect (CardioSimulator\Win\docs\tcp-protocol.md), plus the start/stop/ack frames the
// NeoCryBaby dialect shares with it.
public abstract partial record TcpMessage
{
    /// <summary>
    /// Play / run command. CardioSimulator sends <see cref="SampleRate"/> and <c>params{pathology,name}</c>;
    /// NeoCryBaby sends <see cref="IntervalMs"/> (and nothing else). <see cref="Pathology"/> also accepts a
    /// top-level <c>pathology</c> (EcgEmulator / named-pipe style).
    /// </summary>
    public sealed record StartCommand : TcpMessage
    {
        public const string TypeName = "start";
        public override string Type => TypeName;

        public int? SampleRate { get; init; }
        public int? IntervalMs { get; init; }
        public IReadOnlyDictionary<string, string> Params { get; init; } = EmptyParams;

        /// <summary><c>params.pathology</c>, or null.</summary>
        public string? Pathology => Params.TryGetValue("pathology", out var p) && p.Length > 0 ? p : null;

        /// <summary><c>params.name</c> (display title), or null.</summary>
        public string? Name => Params.TryGetValue("name", out var n) && n.Length > 0 ? n : null;

        /// <summary>True for a CardioSimulator-style start (it names a rhythm or a sample rate).</summary>
        public bool IsEcgStart => Pathology is not null || SampleRate is not null;

        private static readonly IReadOnlyDictionary<string, string> EmptyParams = new Dictionary<string, string>();
    }

    /// <summary>Stop / pause. No fields.</summary>
    public sealed record StopCommand : TcpMessage
    {
        public const string TypeName = "stop";
        public override string Type => TypeName;
    }

    /// <summary>
    /// Cache probe: "do you already hold this rhythm?". Answered with exactly one verdict
    /// <c>{"id":…,"status":"ok"|"no_data"}</c>; on <c>no_data</c> the client sends a <see cref="RhythmMessage"/>.
    /// </summary>
    public sealed record QueryCommand : TcpMessage
    {
        public const string TypeName = "query";
        public override string Type => TypeName;

        public required string Pathology { get; init; }
        /// <summary>64-bit FNV-1a fingerprint of the samples, 16 lowercase hex chars (see <see cref="WaveformHash"/>).</summary>
        public string? Hash { get; init; }
        /// <summary>Human-readable content revision: <c>"0"</c> as shipped, else 8 hex chars of the hash.</summary>
        public string? Revision { get; init; }
    }

    /// <summary>
    /// A whole recorded rhythm in one (possibly multi-MB) line: raw ADC samples per lead, baseline 1024,
    /// 1024 counts/mV. Unknown lead tokens are skipped by the decoder.
    /// </summary>
    public sealed record RhythmMessage : TcpMessage
    {
        public const string TypeName = "rhythm";
        public override string Type => TypeName;

        public required string Pathology { get; init; }
        public int? SampleRate { get; init; }
        public string? Revision { get; init; }
        public IReadOnlyDictionary<EcgLead, int[]> Leads { get; init; } = EmptyLeads;

        private static readonly IReadOnlyDictionary<EcgLead, int[]> EmptyLeads = new Dictionary<EcgLead, int[]>();
    }

    /// <summary>The client's wall clock, first line of every CardioSimulator connection. Never answered.</summary>
    public sealed record TimeMessage : TcpMessage
    {
        public const string TypeName = "time";
        public override string Type => TypeName;

        /// <summary>ISO-8601 with offset, e.g. <c>2026-09-17T13:35:12.345+03:00</c>.</summary>
        public required string Datetime { get; init; }
    }

    /// <summary>Deprecated streamed chunk (older CardioSimulator builds). Accepted and ignored.</summary>
    public sealed record PointsMessage : TcpMessage
    {
        public const string TypeName = "points";
        public override string Type => TypeName;

        public EcgLead? Lead { get; init; }
        public string? Identy { get; init; }
        public int Offset { get; init; }
        public IReadOnlyList<float> Values { get; init; } = Array.Empty<float>();
    }

    /// <summary>Header of a binary upload: the line is followed by exactly <see cref="Size"/> raw bytes.</summary>
    public sealed record UploadMessage : TcpMessage
    {
        public const string TypeName = "upload";
        public override string Type => TypeName;

        public required string Filename { get; init; }
        public required long Size { get; init; }
    }

    /// <summary>
    /// Acknowledgement. Union of the CardioSimulator upload ack (<c>filename</c>, <c>bytes</c>/<c>size</c>) and
    /// the NeoCryBaby ack (<c>ok</c>, <c>status</c>, <c>size</c>, <c>message</c>).
    /// </summary>
    public sealed record AckMessage : TcpMessage
    {
        public const string TypeName = "ack";
        public override string Type => TypeName;

        public bool? Ok { get; init; }
        public string? Status { get; init; }
        public string? Filename { get; init; }
        public long? Size { get; init; }
        public long? Bytes { get; init; }
        public string? Message { get; init; }
    }
}
