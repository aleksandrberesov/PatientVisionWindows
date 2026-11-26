namespace PatientVision.Core.Network;

// MatrSim Labor (the obstetric simulator's instructor app) talks the robot protocol, which is the NeoCryBaby patient
// dialect plus these frames (MatrSimLabor\docs\server\03-protocol-reference.md §3-§4). PatientVision understands the
// two a monitor can act on, so an instructor pointed at the monitor gets a working link instead of a stream of
// dropped frames. Every field is optional; null / missing means "keep the current value".
public abstract partial record TcpMessage
{
    /// <summary>
    /// A full snapshot of the labour (about once a second). The monitor shows only the maternal vital signs:
    /// <c>maternal.hr</c> → heart and pulse rate, <c>maternal.rr</c> → respiratory rate, <c>maternal.ecgRhythm</c> →
    /// ECG rhythm. The fetal rate is decoded for the traffic log only.
    /// </summary>
    public sealed record LaborStateMessage : TcpMessage
    {
        public const string TypeName = "labor_state";
        public override string Type => TypeName;

        /// <summary>The sender's snapshot counter (the robot refuses a state that is not newer; the monitor does not).</summary>
        public long? Seq { get; init; }
        public long? ElapsedMs { get; init; }
        public double? MaternalHr { get; init; }
        public double? MaternalRr { get; init; }
        /// <summary><c>sinus</c>, <c>svt</c>, <c>vt</c>, <c>vf</c>, <c>asystole</c> or <c>af</c> (atrial fibrillation).</summary>
        public string? MaternalEcgRhythm { get; init; }
        public double? FetalHr { get; init; }
    }

    /// <summary>Poll for graded trainee actions; answered with <see cref="ActionsMessage"/> carrying the same id.</summary>
    public sealed record ActionsRequestCommand : TcpMessage
    {
        public const string TypeName = "actions_request";
        public override string Type => TypeName;

        /// <summary>The last action <c>seq</c> the client has seen.</summary>
        public long? After { get; init; }
    }

    /// <summary>Reply to <see cref="ActionsRequestCommand"/>. A monitor grades nothing, so <c>events</c> is always empty.</summary>
    public sealed record ActionsMessage : TcpMessage
    {
        public const string TypeName = "actions";
        public override string Type => TypeName;
    }
}
