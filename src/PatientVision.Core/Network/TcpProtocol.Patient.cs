using System.Text.Json;
using static PatientVision.Core.Network.JsonFields;

namespace PatientVision.Core.Network;

// NeoCryBaby patient-state dialect. Wire keys and nesting follow NeoCryBaby's TcpProtocol (the encoder writes the
// duplicate heart.heart_rate / breath.breath_rate keys its older decoders fall back to).
public static partial class TcpProtocol
{
    private static bool WritePatient(Utf8JsonWriter w, TcpMessage message)
    {
        switch (message)
        {
            case TcpMessage.VitalsMessage v:
                if (v.ElapsedMs is { } elapsed and not 0) w.WriteNumber("elapsedMs", elapsed);
                if (v.HeartRate is { } hr)
                {
                    w.WriteStartObject("heart");
                    w.WriteNumber("rate", hr);
                    w.WriteNumber("heart_rate", hr);
                    w.WriteEndObject();
                }
                if (v.BpSystolic is { } sys && v.BpDiastolic is { } dia)
                {
                    w.WriteStartArray("pressure");
                    w.WriteNumberValue(sys);
                    w.WriteNumberValue(dia);
                    w.WriteEndArray();
                }
                if (v.RespRate is not null || v.BreathType is not null)
                {
                    w.WriteStartObject("breath");
                    Opt(w, "rate", v.RespRate);
                    Opt(w, "breath_rate", v.RespRate);
                    Opt(w, "breath_type", v.BreathType);
                    w.WriteEndObject();
                }
                Opt(w, "spo2", v.Spo2);
                Opt(w, "etco2", v.EtCo2);
                Opt(w, "t_body", v.TempBody);
                Opt(w, "spo2Pre", v.Spo2Pre);
                Opt(w, "spo2Post", v.Spo2Post);
                return true;
            case TcpMessage.CprMessage c:
                w.WriteStartObject("cpr");
                w.WriteBoolean("active", c.Active);
                Opt(w, "ratePerMin", c.RatePerMin);
                Opt(w, "depthCm", c.DepthCm);
                Opt(w, "releaseDepthCm", c.ReleaseDepthCm);
                Opt(w, "cycleCount", c.CycleCount);
                Opt(w, "ratio", c.Ratio);
                w.WriteEndObject();
                return true;
            case TcpMessage.EventMessage e:
                w.WriteString("category", e.Category);
                w.WriteString("message", e.Message);
                if (e.OffsetMs is { } offset and not 0) w.WriteNumber("offsetMs", offset);
                Opt(w, "value", e.Value);
                Opt(w, "tag", e.Tag);
                return true;
            case TcpMessage.MonitorConfigMessage m:
                Group(w, "ecg", m.EcgAmplitudeMv is not null, () => Opt(w, "amplitude_mv", m.EcgAmplitudeMv));
                Group(w, "pleth", m.PerfusionIndex is not null, () => Opt(w, "perfusion_index", m.PerfusionIndex));
                Group(w, "capno", m.CapnoWaveformShape is not null, () => Opt(w, "waveform_shape", m.CapnoWaveformShape));
                Group(w, "resp", m.RespWaveformType is not null || m.RespTidalVolumeEst is not null, () =>
                {
                    Opt(w, "waveform_type", m.RespWaveformType);
                    Opt(w, "tidal_volume_est", m.RespTidalVolumeEst);
                });
                return true;
            case TcpMessage.ClinicalStateMessage s:
                Group(w, "patient_data", s.AgeHours is not null || s.WeightKg is not null || s.HeightCm is not null || s.Gender is not null, () =>
                {
                    Opt(w, "age", s.AgeHours);
                    Opt(w, "weight", s.WeightKg);
                    Opt(w, "height", s.HeightCm);
                    Opt(w, "gender", s.Gender);
                });
                Opt(w, "cvp", s.Cvp);
                Opt(w, "CO", s.CardiacOutput);
                Opt(w, "icp", s.Icp);
                Group(w, "ventilation", s.Peep is not null || s.TidalVolume is not null || s.FiO2 is not null, () =>
                {
                    Opt(w, "peep", s.Peep);
                    Opt(w, "tv", s.TidalVolume);
                    Opt(w, "fio2", s.FiO2);
                });
                return true;
            case TcpMessage.BatteryRequestCommand:
                return true;
            case TcpMessage.BatteryMessage b:
                w.WriteNumber("percent", b.Percent);
                return true;
            case TcpMessage.SensorsRequestCommand r:
                Strings(w, "sensors", r.Sensors);
                return true;
            case TcpMessage.SensorsMessage s:
                w.WriteStartObject("values");
                foreach (var (k, v) in s.Values) w.WriteNumber(k, v);
                w.WriteEndObject();
                return true;
            default:
                return WriteLabor(w, message);
        }
    }

    private static TcpMessage? ReadPatient(string type, JsonElement o) => type switch
    {
        TcpMessage.VitalsMessage.TypeName => new TcpMessage.VitalsMessage
        {
            ElapsedMs = Long(o, "elapsedMs"),
            HeartRate = Num(o, "heart", "rate") ?? Num(o, "heart", "heart_rate"),
            RespRate = Num(o, "breath", "rate") ?? Num(o, "breath", "breath_rate"),
            BreathType = WireNames.NormalizeBreathType(Obj(o, "breath") is { } b ? Str(b, "breath_type") : null),
            BpSystolic = NumAt(o, "pressure", 0),
            BpDiastolic = NumAt(o, "pressure", 1),
            Spo2 = Num(o, "spo2"),
            EtCo2 = Num(o, "etco2"),
            TempBody = Num(o, "t_body"),
            Spo2Pre = Num(o, "spo2Pre"),
            Spo2Post = Num(o, "spo2Post"),
        },
        TcpMessage.CprMessage.TypeName => ReadCpr(Obj(o, "cpr") ?? o),
        TcpMessage.EventMessage.TypeName => new TcpMessage.EventMessage
        {
            Category = Str(o, "category") ?? throw Missing("category"),
            Message = Str(o, "message") ?? throw Missing("message"),
            OffsetMs = Long(o, "offsetMs"),
            Value = Num(o, "value"),
            Tag = Str(o, "tag"),
        },
        TcpMessage.MonitorConfigMessage.TypeName => new TcpMessage.MonitorConfigMessage
        {
            EcgAmplitudeMv = Num(o, "ecg", "amplitude_mv"),
            PerfusionIndex = Num(o, "pleth", "perfusion_index"),
            CapnoWaveformShape = Int(o, "capno", "waveform_shape"),
            RespWaveformType = Int(o, "resp", "waveform_type"),
            RespTidalVolumeEst = Num(o, "resp", "tidal_volume_est"),
        },
        TcpMessage.ClinicalStateMessage.TypeName => new TcpMessage.ClinicalStateMessage
        {
            AgeHours = Num(o, "patient_data", "age"),
            WeightKg = Num(o, "patient_data", "weight"),
            HeightCm = Num(o, "patient_data", "height"),
            Gender = Int(o, "patient_data", "gender"),
            Cvp = Num(o, "cvp"),
            CardiacOutput = Num(o, "CO"),
            Icp = Num(o, "icp"),
            Peep = Num(o, "ventilation", "peep"),
            TidalVolume = Num(o, "ventilation", "tv"),
            FiO2 = Num(o, "ventilation", "fio2"),
        },
        TcpMessage.BatteryRequestCommand.TypeName => new TcpMessage.BatteryRequestCommand(),
        TcpMessage.BatteryMessage.TypeName => new TcpMessage.BatteryMessage
        {
            Percent = Num(o, "percent") ?? throw Missing("percent"),
        },
        TcpMessage.SensorsRequestCommand.TypeName => new TcpMessage.SensorsRequestCommand
        {
            Sensors = StrList(o, "sensors") ?? Array.Empty<string>(),
        },
        TcpMessage.SensorsMessage.TypeName => new TcpMessage.SensorsMessage
        {
            Values = NumMap(o, "values") ?? throw Missing("values"),
        },
        _ => ReadLabor(type, o),
    };

    private static TcpMessage.CprMessage ReadCpr(JsonElement c) => new()
    {
        Active = Bool(c, "active") ?? true,
        RatePerMin = Num(c, "ratePerMin"),
        DepthCm = Num(c, "depthCm"),
        ReleaseDepthCm = Num(c, "releaseDepthCm"),
        CycleCount = Int(c, "cycleCount"),
        Ratio = Str(c, "ratio"),
    };

    /// <summary>Writes <c>"key":{…}</c> only when the group has at least one field.</summary>
    private static void Group(Utf8JsonWriter w, string key, bool any, Action body)
    {
        if (!any) return;
        w.WriteStartObject(key);
        body();
        w.WriteEndObject();
    }
}
