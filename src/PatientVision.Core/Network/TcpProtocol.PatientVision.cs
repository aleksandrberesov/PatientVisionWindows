using System.Text.Json;
using static PatientVision.Core.Network.JsonFields;
using Pm = PatientVision.Core.Network.TcpMessage.ParametersMessage;

namespace PatientVision.Core.Network;

// PatientVision extensions (pv-1). snake_case keys; every field optional.
public static partial class TcpProtocol
{
    private static void WritePatientVision(Utf8JsonWriter w, TcpMessage message)
    {
        switch (message)
        {
            case TcpMessage.HelloMessage h:
                Opt(w, "protocol", h.Protocol);
                Opt(w, "app", h.App);
                Opt(w, "version", h.Version);
                Opt(w, "role", h.Role);
                if (h.Capabilities.Count > 0) Strings(w, "capabilities", h.Capabilities);
                break;
            case TcpMessage.WelcomeMessage m:
                Opt(w, "protocol", m.Protocol);
                Opt(w, "app", m.App);
                Opt(w, "version", m.Version);
                Strings(w, "capabilities", m.Capabilities);
                w.WriteStartArray("ports");
                foreach (var p in m.Ports) w.WriteNumberValue(p);
                w.WriteEndArray();
                Opt(w, "session", m.Session);
                break;
            case TcpMessage.PongMessage p:
                Opt(w, "datetime", p.Datetime);
                break;
            case TcpMessage.PatientInfoMessage p:
                Opt(w, "name", p.Name);
                Opt(w, "mrn", p.Mrn);
                Opt(w, "bed", p.Bed);
                Opt(w, "unit", p.Unit);
                Opt(w, "category", p.Category);
                Opt(w, "gender", p.Gender);
                Opt(w, "age_years", p.AgeYears);
                Opt(w, "weight_kg", p.WeightKg);
                Opt(w, "height_cm", p.HeightCm);
                break;
            case Pm p:
                WriteParameters(w, p);
                break;
            case TcpMessage.AlarmLimitsMessage l:
                w.WriteStartObject("limits");
                foreach (var (key, d) in l.Limits)
                {
                    w.WriteStartObject(key);
                    Opt(w, "low", d.Low);
                    Opt(w, "high", d.High);
                    Opt(w, "enabled", d.Enabled);
                    w.WriteEndObject();
                }
                w.WriteEndObject();
                break;
            case TcpMessage.AlarmMessage a:
                Opt(w, "alarm_id", a.AlarmId);
                Opt(w, "code", a.Code);
                Opt(w, "text", a.Text);
                Opt(w, "priority", a.Priority);
                Opt(w, "parameter", a.Parameter);
                w.WriteBoolean("active", a.Active);
                break;
            case TcpMessage.NibpMessage n:
                Opt(w, "command", n.Command);
                Opt(w, "interval_min", n.IntervalMin);
                break;
            case TcpMessage.MonitorSettingsMessage s:
                Opt(w, "sweep_mm_s", s.SweepMmS);
                Opt(w, "resp_sweep_mm_s", s.RespSweepMmS);
                Opt(w, "cardiac_sweep_px_s", s.CardiacSweepPxS);
                Opt(w, "resp_sweep_px_s", s.RespSweepPxS);
                Opt(w, "top_lead", s.TopLead);
                Opt(w, "bottom_lead", s.BottomLead);
                Opt(w, "ecg_gain", s.EcgGain);
                Opt(w, "qrs_tone", s.QrsTone);
                Opt(w, "alarm_volume", s.AlarmVolume);
                Opt(w, "qrs_volume", s.QrsVolume);
                Opt(w, "frozen", s.Frozen);
                Opt(w, "privacy", s.Privacy);
                Opt(w, "standby", s.Standby);
                Opt(w, "language", s.Language);
                Opt(w, "clock_24h", s.Clock24h);
                break;
            case TcpMessage.MonitorStatusMessage s:
                w.WriteBoolean("running", s.Running);
                Opt(w, "hr", s.Hr);
                Opt(w, "spo2", s.Spo2);
                Opt(w, "rhythm", s.Rhythm);
                Opt(w, "recorded_pathology", s.RecordedPathology);
                w.WriteStartArray("alarms");
                foreach (var a in s.Alarms)
                {
                    w.WriteStartObject();
                    w.WriteString("code", a.Code);
                    w.WriteString("text", a.Text);
                    w.WriteString("priority", a.Priority);
                    Opt(w, "parameter", a.Parameter);
                    w.WriteBoolean("acknowledged", a.Acknowledged);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                Opt(w, "audio", s.Audio);
                w.WriteBoolean("silenced", s.Silenced);
                w.WriteBoolean("nbp_busy", s.NbpBusy);
                Opt(w, "battery", s.Battery);
                w.WriteBoolean("frozen", s.Frozen);
                w.WriteBoolean("standby", s.Standby);
                Opt(w, "clients", s.Clients);
                break;
            case TcpMessage.MonitorEventMessage e:
                w.WriteString("kind", e.Kind);
                Opt(w, "code", e.Code);
                Opt(w, "text", e.Text);
                Opt(w, "priority", e.Priority);
                Opt(w, "parameter", e.Parameter);
                Opt(w, "value", e.Value);
                Opt(w, "datetime", e.Datetime);
                break;
        }
    }

    private static void WriteParameters(Utf8JsonWriter w, Pm p)
    {
        if (p.Ecg is { } e)
        {
            w.WriteStartObject("ecg");
            Opt(w, "hr", e.Hr);
            Opt(w, "rhythm", e.Rhythm);
            Opt(w, "pathology", e.Pathology);
            Opt(w, "pvc_per_min", e.PvcPerMin);
            Opt(w, "amplitude_mv", e.AmplitudeMv);
            Opt(w, "top_lead", e.TopLead);
            Opt(w, "bottom_lead", e.BottomLead);
            Opt(w, "leads_off", e.LeadsOff);
            w.WriteEndObject();
        }
        if (p.Spo2 is { } s)
        {
            w.WriteStartObject("spo2");
            Opt(w, "value", s.Value);
            Opt(w, "pulse", s.Pulse);
            Opt(w, "perf", s.Perf);
            Opt(w, "sensor_off", s.SensorOff);
            w.WriteEndObject();
        }
        WritePressure(w, "abp", p.Abp);
        Opt(w, "cvp", p.Cvp);
        WritePressure(w, "pap", p.Pap);
        if (p.Paw is { } paw)
        {
            w.WriteStartObject("paw");
            Opt(w, "pip", paw.Pip);
            Opt(w, "pmean", paw.Pmean);
            Opt(w, "peep", paw.Peep);
            w.WriteEndObject();
        }
        if (p.Flow is { } f)
        {
            w.WriteStartObject("flow");
            Opt(w, "rr_set", f.RrSet);
            Opt(w, "tv_set", f.TvSet);
            Opt(w, "mv_set", f.MvSet);
            Opt(w, "rr", f.Rr);
            Opt(w, "tv", f.Tv);
            Opt(w, "mv", f.Mv);
            w.WriteEndObject();
        }
        Opt(w, "resp_rate", p.RespRate);
        if (p.Co2 is { } c)
        {
            w.WriteStartObject("co2");
            Opt(w, "et", c.Et);
            Opt(w, "awrr", c.AwRr);
            Opt(w, "im", c.Im);
            Opt(w, "shape", c.Shape);
            w.WriteEndObject();
        }
        if (p.Cco is { } cco)
        {
            w.WriteStartObject("cco");
            Opt(w, "cco", cco.Cco);
            Opt(w, "cci", cco.Cci);
            Opt(w, "sv", cco.Sv);
            Opt(w, "svr", cco.Svr);
            w.WriteEndObject();
        }
        WritePressure(w, "nbp", p.Nbp);
        if (p.Temp is { } t)
        {
            w.WriteStartObject("temp");
            Opt(w, "t1", t.T1);
            Opt(w, "t2", t.T2);
            w.WriteEndObject();
        }
        Opt(w, "svo2", p.Svo2);
        if (p.OtherBed is { } b)
        {
            w.WriteStartObject("other_bed");
            Opt(w, "label", b.Label);
            Opt(w, "bed", b.Bed);
            Opt(w, "hr", b.Hr);
            Opt(w, "spo2", b.Spo2);
            Opt(w, "nbp_sys", b.NbpSys);
            Opt(w, "nbp_dia", b.NbpDia);
            Opt(w, "nbp_mean", b.NbpMean);
            w.WriteEndObject();
        }
    }

    private static void WritePressure(Utf8JsonWriter w, string key, Pm.PressureGroup? p)
    {
        if (p is null) return;
        w.WriteStartObject(key);
        Opt(w, "sys", p.Sys);
        Opt(w, "dia", p.Dia);
        Opt(w, "mean", p.Mean);
        w.WriteEndObject();
    }

    private static TcpMessage? ReadPatientVision(string type, JsonElement o) => type switch
    {
        TcpMessage.HelloMessage.TypeName => new TcpMessage.HelloMessage
        {
            Protocol = Str(o, "protocol"),
            App = Str(o, "app"),
            Version = Str(o, "version"),
            Role = Str(o, "role"),
            Capabilities = StrList(o, "capabilities") ?? Array.Empty<string>(),
        },
        TcpMessage.WelcomeMessage.TypeName => new TcpMessage.WelcomeMessage
        {
            Protocol = Str(o, "protocol"),
            App = Str(o, "app"),
            Version = Str(o, "version"),
            Capabilities = StrList(o, "capabilities") ?? Array.Empty<string>(),
            Ports = IntList(o, "ports") ?? Array.Empty<int>(),
            Session = Int(o, "session"),
        },
        TcpMessage.PingMessage.TypeName => new TcpMessage.PingMessage(),
        TcpMessage.PongMessage.TypeName => new TcpMessage.PongMessage { Datetime = Str(o, "datetime") },
        TcpMessage.PatientInfoMessage.TypeName => ReadPatientInfo(Obj(o, "patient") ?? o),
        Pm.TypeName => ReadParameters(o),
        TcpMessage.AlarmLimitsMessage.TypeName => new TcpMessage.AlarmLimitsMessage { Limits = ReadLimits(o) },
        TcpMessage.AlarmMessage.TypeName => new TcpMessage.AlarmMessage
        {
            AlarmId = Str(o, "alarm_id"),
            Code = Str(o, "code"),
            Text = Str(o, "text"),
            Priority = Str(o, "priority"),
            Parameter = Str(o, "parameter"),
            Active = Bool(o, "active") ?? true,
        },
        TcpMessage.NibpMessage.TypeName => new TcpMessage.NibpMessage
        {
            Command = Str(o, "command"),
            IntervalMin = Int(o, "interval_min"),
        },
        TcpMessage.MonitorSettingsMessage.TypeName => new TcpMessage.MonitorSettingsMessage
        {
            SweepMmS = Num(o, "sweep_mm_s"),
            RespSweepMmS = Num(o, "resp_sweep_mm_s"),
            CardiacSweepPxS = Num(o, "cardiac_sweep_px_s"),
            RespSweepPxS = Num(o, "resp_sweep_px_s"),
            TopLead = Str(o, "top_lead"),
            BottomLead = Str(o, "bottom_lead"),
            EcgGain = Num(o, "ecg_gain"),
            QrsTone = Bool(o, "qrs_tone"),
            AlarmVolume = Int(o, "alarm_volume"),
            QrsVolume = Int(o, "qrs_volume"),
            Frozen = Bool(o, "frozen"),
            Privacy = Bool(o, "privacy"),
            Standby = Bool(o, "standby"),
            Language = Str(o, "language"),
            Clock24h = Bool(o, "clock_24h"),
        },
        TcpMessage.MonitorStatusRequest.TypeName => new TcpMessage.MonitorStatusRequest(),
        TcpMessage.MonitorStatusMessage.TypeName => new TcpMessage.MonitorStatusMessage
        {
            Running = Bool(o, "running") ?? false,
            Hr = Num(o, "hr"),
            Spo2 = Num(o, "spo2"),
            Rhythm = Str(o, "rhythm"),
            RecordedPathology = Str(o, "recorded_pathology"),
            Alarms = ReadAlarmInfos(o),
            Audio = Str(o, "audio"),
            Silenced = Bool(o, "silenced") ?? false,
            NbpBusy = Bool(o, "nbp_busy") ?? false,
            Battery = Int(o, "battery"),
            Frozen = Bool(o, "frozen") ?? false,
            Standby = Bool(o, "standby") ?? false,
            Clients = Int(o, "clients"),
        },
        TcpMessage.MonitorEventMessage.TypeName => new TcpMessage.MonitorEventMessage
        {
            Kind = Str(o, "kind") ?? throw Missing("kind"),
            Code = Str(o, "code"),
            Text = Str(o, "text"),
            Priority = Str(o, "priority"),
            Parameter = Str(o, "parameter"),
            Value = Num(o, "value"),
            Datetime = Str(o, "datetime"),
        },
        _ => null,
    };

    private static TcpMessage.PatientInfoMessage ReadPatientInfo(JsonElement p) => new()
    {
        Name = Str(p, "name"),
        Mrn = Str(p, "mrn"),
        Bed = Str(p, "bed"),
        Unit = Str(p, "unit"),
        Category = Str(p, "category"),
        Gender = Int(p, "gender"),
        AgeYears = Num(p, "age_years"),
        WeightKg = Num(p, "weight_kg") ?? Num(p, "weight"),
        HeightCm = Num(p, "height_cm") ?? Num(p, "height"),
    };

    private static Pm ReadParameters(JsonElement o)
    {
        Pm.Spo2Group? spo2 = null;
        if (Obj(o, "spo2") is { } s)
        {
            spo2 = new Pm.Spo2Group { Value = Num(s, "value"), Pulse = Num(s, "pulse"), Perf = Num(s, "perf"), SensorOff = Bool(s, "sensor_off") };
        }
        else if (Num(o, "spo2") is { } spo2Value)
        {
            spo2 = new Pm.Spo2Group { Value = spo2Value }; // shorthand "spo2": 97
        }

        return new Pm
        {
            Ecg = Obj(o, "ecg") is { } e
                ? new Pm.EcgGroup
                {
                    Hr = Num(e, "hr"),
                    Rhythm = Str(e, "rhythm"),
                    Pathology = Str(e, "pathology"),
                    PvcPerMin = Int(e, "pvc_per_min"),
                    AmplitudeMv = Num(e, "amplitude_mv"),
                    TopLead = Str(e, "top_lead"),
                    BottomLead = Str(e, "bottom_lead"),
                    LeadsOff = Bool(e, "leads_off"),
                }
                : null,
            Spo2 = spo2,
            Abp = ReadPressure(o, "abp"),
            Cvp = Num(o, "cvp"),
            Pap = ReadPressure(o, "pap"),
            Paw = Obj(o, "paw") is { } paw
                ? new Pm.PawGroup { Pip = Num(paw, "pip"), Pmean = Num(paw, "pmean"), Peep = Num(paw, "peep") }
                : null,
            Flow = Obj(o, "flow") is { } f
                ? new Pm.FlowGroup
                {
                    RrSet = Num(f, "rr_set"),
                    TvSet = Num(f, "tv_set"),
                    MvSet = Num(f, "mv_set"),
                    Rr = Num(f, "rr"),
                    Tv = Num(f, "tv"),
                    Mv = Num(f, "mv"),
                }
                : null,
            RespRate = Num(o, "resp_rate"),
            Co2 = Obj(o, "co2") is { } c
                ? new Pm.Co2Group
                {
                    Et = Num(c, "et"),
                    AwRr = Num(c, "awrr"),
                    Im = Num(c, "im"),
                    Shape = Int(c, "shape") ?? WireNames.ParseCapnoShape(Str(c, "shape")),
                }
                : null,
            Cco = Obj(o, "cco") is { } cco
                ? new Pm.CcoGroup { Cco = Num(cco, "cco"), Cci = Num(cco, "cci"), Sv = Num(cco, "sv"), Svr = Num(cco, "svr") }
                : null,
            Nbp = ReadPressure(o, "nbp"),
            Temp = Obj(o, "temp") is { } t ? new Pm.TempGroup { T1 = Num(t, "t1"), T2 = Num(t, "t2") } : null,
            Svo2 = Num(o, "svo2"),
            OtherBed = Obj(o, "other_bed") is { } b
                ? new Pm.OtherBedGroup
                {
                    Label = Str(b, "label"),
                    Bed = Str(b, "bed"),
                    Hr = Num(b, "hr"),
                    Spo2 = Num(b, "spo2"),
                    NbpSys = Num(b, "nbp_sys"),
                    NbpDia = Num(b, "nbp_dia"),
                    NbpMean = Num(b, "nbp_mean"),
                }
                : null,
        };
    }

    private static Pm.PressureGroup? ReadPressure(JsonElement o, string key) =>
        Obj(o, key) is { } p ? new Pm.PressureGroup { Sys = Num(p, "sys"), Dia = Num(p, "dia"), Mean = Num(p, "mean") } : null;

    private static IReadOnlyDictionary<string, TcpMessage.LimitDelta> ReadLimits(JsonElement o)
    {
        var result = new Dictionary<string, TcpMessage.LimitDelta>(StringComparer.Ordinal);
        if (Obj(o, "limits") is not { } limits) return result;
        foreach (var p in limits.EnumerateObject())
        {
            if (p.Value.ValueKind != JsonValueKind.Object) continue;
            result[p.Name] = new TcpMessage.LimitDelta(Num(p.Value, "low"), Num(p.Value, "high"), Bool(p.Value, "enabled"));
        }
        return result;
    }

    private static IReadOnlyList<TcpMessage.AlarmInfo> ReadAlarmInfos(JsonElement o)
    {
        if (!TryGet(o, "alarms", out var arr) || arr.ValueKind != JsonValueKind.Array) return Array.Empty<TcpMessage.AlarmInfo>();
        var list = new List<TcpMessage.AlarmInfo>(arr.GetArrayLength());
        foreach (var a in arr.EnumerateArray())
        {
            if (a.ValueKind != JsonValueKind.Object) continue;
            list.Add(new TcpMessage.AlarmInfo(
                Str(a, "code") ?? string.Empty,
                Str(a, "text") ?? string.Empty,
                Str(a, "priority") ?? string.Empty,
                Str(a, "parameter"),
                Bool(a, "acknowledged") ?? false));
        }
        return list;
    }
}
