using System.Text.Json;
using static PatientVision.Core.Network.JsonFields;

namespace PatientVision.Core.Network;

// MatrSim Labor frames (see TcpMessage.Labor.cs). Wire keys are camelCase, as the labor app writes them.
public static partial class TcpProtocol
{
    private static bool WriteLabor(Utf8JsonWriter w, TcpMessage message)
    {
        switch (message)
        {
            case TcpMessage.LaborStateMessage s:
                Opt(w, "seq", s.Seq);
                if (s.ElapsedMs is { } elapsed and not 0) w.WriteNumber("elapsedMs", elapsed);
                Group(w, "maternal", s.MaternalHr is not null || s.MaternalRr is not null || s.MaternalEcgRhythm is not null, () =>
                {
                    Opt(w, "hr", s.MaternalHr);
                    Opt(w, "rr", s.MaternalRr);
                    Opt(w, "ecgRhythm", s.MaternalEcgRhythm);
                });
                Group(w, "fetal", s.FetalHr is not null, () => Opt(w, "fhr", s.FetalHr));
                return true;
            case TcpMessage.ActionsRequestCommand r:
                Opt(w, "after", r.After);
                return true;
            case TcpMessage.ActionsMessage:
                w.WriteStartArray("events");
                w.WriteEndArray();
                return true;
            default:
                return false;
        }
    }

    private static TcpMessage? ReadLabor(string type, JsonElement o) => type switch
    {
        TcpMessage.LaborStateMessage.TypeName => new TcpMessage.LaborStateMessage
        {
            Seq = Long(o, "seq"),
            ElapsedMs = Long(o, "elapsedMs"),
            MaternalHr = Num(o, "maternal", "hr"),
            MaternalRr = Num(o, "maternal", "rr"),
            MaternalEcgRhythm = Obj(o, "maternal") is { } maternal ? Str(maternal, "ecgRhythm") : null,
            FetalHr = Num(o, "fetal", "fhr"),
        },
        TcpMessage.ActionsRequestCommand.TypeName => new TcpMessage.ActionsRequestCommand { After = Long(o, "after") },
        TcpMessage.ActionsMessage.TypeName => new TcpMessage.ActionsMessage(),
        _ => null,
    };
}
