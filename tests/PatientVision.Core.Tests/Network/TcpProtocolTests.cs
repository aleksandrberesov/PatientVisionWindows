using System.Text;
using PatientVision.Core.Network;
using Pm = PatientVision.Core.Network.TcpMessage.ParametersMessage;

namespace PatientVision.Core.Tests.Network;

public class TcpProtocolTests
{
    /// <summary>One fully populated instance of every message type.</summary>
    public static IEnumerable<object[]> AllMessages() => Samples().Select(m => new object[] { m });

    private static IEnumerable<TcpMessage> Samples()
    {
        // CardioSimulator ECG dialect
        yield return new TcpMessage.StartCommand
        {
            Id = "s1", Uid = "u1", SampleRate = 500,
            Params = new Dictionary<string, string> { ["pathology"] = "ecg42200", ["name"] = "Sinus rhythm" },
        };
        yield return new TcpMessage.StartCommand { IntervalMs = 1000 };
        yield return new TcpMessage.StopCommand { Id = "s2" };
        yield return new TcpMessage.QueryCommand { Id = "q", Pathology = "ecg42200", Revision = "0", Hash = "3af9c1e0b2d4e5f6" };
        yield return new TcpMessage.RhythmMessage
        {
            Id = "r", Pathology = "ecg42200", Revision = "abc123ef", SampleRate = 500,
            Leads = new Dictionary<EcgLead, int[]> { [EcgLead.I] = new[] { 1024, 1000 }, [EcgLead.V3] = new[] { 959, -1 } },
        };
        yield return new TcpMessage.TimeMessage { Id = "t", Datetime = "2026-09-17T13:35:12.345+03:00" };
        yield return new TcpMessage.PointsMessage { Lead = EcgLead.II, Identy = "series-1", Offset = 10, Values = new[] { 0.1f, 0.25f } };
        yield return new TcpMessage.UploadMessage { Id = "u", Filename = "manifest.txt", Size = 8123 };
        yield return new TcpMessage.AckMessage { Id = "a", Ok = true, Filename = "manifest.txt", Status = "ok", Size = 1, Bytes = 2, Message = "m" };
        // NeoCryBaby patient dialect
        yield return new TcpMessage.VitalsMessage
        {
            ElapsedMs = 15000, HeartRate = 135, RespRate = 45, BreathType = "full", BpSystolic = 65, BpDiastolic = 42,
            Spo2 = 92.8, EtCo2 = 38, TempBody = 36.6, Spo2Pre = 95, Spo2Post = 88,
        };
        yield return new TcpMessage.CprMessage { Active = true, RatePerMin = 110, DepthCm = 4.2, ReleaseDepthCm = 0.1, CycleCount = 4, Ratio = "3:1" };
        yield return new TcpMessage.EventMessage { Category = "Medication", Message = "Drug given", OffsetMs = 24000, Value = 0.032, Tag = "adrenaline" };
        yield return new TcpMessage.MonitorConfigMessage { EcgAmplitudeMv = 1.5, PerfusionIndex = 2.4, CapnoWaveformShape = 1, RespWaveformType = 2, RespTidalVolumeEst = 35 };
        yield return new TcpMessage.ClinicalStateMessage
        {
            AgeHours = 0.5, WeightKg = 3.2, HeightCm = 50, Gender = 1, Cvp = 4, CardiacOutput = 0.5, Icp = 5, Peep = 4, TidalVolume = 20, FiO2 = 21,
        };
        yield return new TcpMessage.BatteryRequestCommand { Id = "e8e60f32-b365-49a3-b26b-85ac84026cad" };
        yield return new TcpMessage.BatteryMessage { Id = "b", Percent = 87 };
        yield return new TcpMessage.SensorsRequestCommand { Id = "sr", Sensors = new[] { "lidar", "press" } };
        yield return new TcpMessage.SensorsMessage { Id = "sv", Values = new Dictionary<string, double> { ["lidar"] = 4200000, ["press"] = 0 } };
        // MatrSim Labor (robot protocol)
        yield return new TcpMessage.LaborStateMessage
        {
            Id = "6759412b-7679-42a9-aace-cf7754b04975/2", Seq = 2, ElapsedMs = 2000, MaternalHr = 118, MaternalRr = 22, MaternalEcgRhythm = "af", FetalHr = 142,
        };
        yield return new TcpMessage.ActionsRequestCommand { Id = "ar", After = 3 };
        yield return new TcpMessage.ActionsMessage { Id = "ar" };
        // PatientVision extensions
        yield return new TcpMessage.HelloMessage { Id = "h", Protocol = "pv-1", App = "NeoCryBaby", Version = "2.1", Role = "controller", Capabilities = new[] { "events", "vitals" } };
        yield return new TcpMessage.WelcomeMessage { Id = "h", Protocol = "pv-1", App = "PatientVision", Version = "1.0.0", Capabilities = new[] { "ecg" }, Ports = new[] { 5001, 5002 }, Session = 3 };
        yield return new TcpMessage.PingMessage { Id = "p" };
        yield return new TcpMessage.PongMessage { Id = "p", Datetime = "2026-10-17T10:00:00.000+03:00" };
        yield return new TcpMessage.PatientInfoMessage
        {
            Id = "pi", Name = "Иванов И.И.", Mrn = "123456", Bed = "12", Unit = "ICU", Category = "adult", Gender = 0, AgeYears = 56, WeightKg = 80, HeightCm = 178,
        };
        yield return FullParameters();
        yield return new TcpMessage.AlarmLimitsMessage
        {
            Id = "l",
            Limits = new Dictionary<string, TcpMessage.LimitDelta>
            {
                ["hr"] = new(50, 120, true),
                ["spo2"] = new(90, null, null),
            },
        };
        yield return new TcpMessage.AlarmMessage { Id = "al", AlarmId = "a1", Code = "VTACH", Text = "VTACH", Priority = "high", Parameter = "hr", Active = true };
        yield return new TcpMessage.NibpMessage { Id = "n", Command = "auto", IntervalMin = 5 };
        yield return new TcpMessage.MonitorSettingsMessage
        {
            Id = "ms", SweepMmS = 25, RespSweepMmS = 6.25, CardiacSweepPxS = 100, RespSweepPxS = 30, TopLead = "II", BottomLead = "V5",
            EcgGain = 2, QrsTone = false, AlarmVolume = 7, QrsVolume = 2, Frozen = true, Privacy = false, Standby = false, Language = "ru", Clock24h = true,
        };
        yield return new TcpMessage.MonitorStatusRequest { Id = "st" };
        yield return new TcpMessage.MonitorStatusMessage
        {
            Id = "st", Running = true, Hr = 72, Spo2 = 98, Rhythm = "recorded", RecordedPathology = "ecg00100",
            Alarms = new[] { new TcpMessage.AlarmInfo("HR_HIGH", "**HR HIGH", "medium", "hr", false) },
            Audio = "paused", Silenced = true, NbpBusy = true, Battery = 80, Frozen = false, Standby = false, Clients = 2,
        };
        yield return new TcpMessage.MonitorEventMessage { Kind = "alarm_raised", Code = "VTACH", Text = "***VTACH", Priority = "high", Parameter = "hr", Value = 180, Datetime = "2026-10-17T10:00:00+03:00" };
    }

    private static Pm FullParameters() => new()
    {
        Id = "pm",
        Ecg = new Pm.EcgGroup { Hr = 72, Rhythm = "afib", Pathology = "ecg1", PvcPerMin = 3, AmplitudeMv = 1.2, TopLead = "I", BottomLead = "II", LeadsOff = false },
        Spo2 = new Pm.Spo2Group { Value = 97, Pulse = 71, Perf = 1.4, SensorOff = false },
        Abp = new Pm.PressureGroup { Sys = 120, Dia = 80, Mean = 93 },
        Cvp = 8,
        Pap = new Pm.PressureGroup { Sys = 25, Dia = 9, Mean = 14 },
        Paw = new Pm.PawGroup { Pip = 20, Pmean = 12, Peep = 5 },
        Flow = new Pm.FlowGroup { RrSet = 15, TvSet = 500, MvSet = 7.5, Rr = 16, Tv = 480, Mv = 7.7 },
        RespRate = 16,
        Co2 = new Pm.Co2Group { Et = 38, AwRr = 16, Im = 0, Shape = 1 },
        Cco = new Pm.CcoGroup { Cco = 5, Cci = 2.8, Sv = 70, Svr = 1100 },
        Nbp = new Pm.PressureGroup { Sys = 118, Dia = 76 },
        Temp = new Pm.TempGroup { T1 = 37.1, T2 = 37.5 },
        Svo2 = 75,
        OtherBed = new Pm.OtherBedGroup { Label = "A-B2", Bed = "ICU 26", Hr = 80, Spo2 = 95, NbpSys = 130, NbpDia = 85, NbpMean = 100 },
    };

    [Theory]
    [MemberData(nameof(AllMessages))]
    public void RoundTrip_EveryType(TcpMessage message)
    {
        var json = TcpProtocol.Encode(message);
        var decoded = TcpProtocol.Decode(json);

        Assert.Equal(message.GetType(), decoded.GetType());
        Assert.Equal(message.Type, decoded.Type);
        Assert.Equal(message.Id, decoded.Id);
        Assert.Equal(message.Uid, decoded.Uid);
        Assert.Equal(json, TcpProtocol.Encode(decoded));
        Assert.True(json.All(c => c < 128), "frames must be pure ASCII: " + json);
    }

    [Fact]
    public void AllMessages_CoverEveryConcreteType()
    {
        var covered = Samples().Select(m => m.GetType()).ToHashSet();
        var all = typeof(TcpMessage).GetNestedTypes()
            .Where(t => t.IsSubclassOf(typeof(TcpMessage)) && !t.IsAbstract)
            .ToList();
        Assert.All(all, t => Assert.Contains(t, covered));
    }

    [Fact]
    public void RoundTrip_PreservesFieldValues()
    {
        var p = (Pm)TcpProtocol.Decode(TcpProtocol.Encode(FullParameters()));
        Assert.Equal(72, p.Ecg!.Hr);
        Assert.Equal("afib", p.Ecg.Rhythm);
        Assert.Equal(3, p.Ecg.PvcPerMin);
        Assert.Equal(1.4, p.Spo2!.Perf);
        Assert.Equal(93, p.Abp!.Mean);
        Assert.Null(p.Nbp!.Mean);
        Assert.Equal(7.7, p.Flow!.Mv);
        Assert.Equal(1, p.Co2!.Shape);
        Assert.Equal(1100, p.Cco!.Svr);
        Assert.Equal(37.5, p.Temp!.T2);
        Assert.Equal("ICU 26", p.OtherBed!.Bed);

        var r = (TcpMessage.RhythmMessage)TcpProtocol.Decode(TcpProtocol.Encode(Samples().OfType<TcpMessage.RhythmMessage>().Single()));
        Assert.Equal(new[] { 959, -1 }, r.Leads[EcgLead.V3]);
        Assert.Equal(500, r.SampleRate);
    }

    [Fact]
    public void Encoder_OmitsNullsAndWritesTypeFirst()
    {
        Assert.Equal("{\"type\":\"vitals\",\"heart\":{\"rate\":120,\"heart_rate\":120}}",
            TcpProtocol.Encode(new TcpMessage.VitalsMessage { HeartRate = 120 }));
        Assert.Equal("{\"type\":\"stop\",\"id\":\"m2\"}", TcpProtocol.Encode(new TcpMessage.StopCommand { Id = "m2" }));
        Assert.Equal("{\"type\":\"parameters\",\"ecg\":{\"hr\":80}}",
            TcpProtocol.Encode(new Pm { Ecg = new Pm.EcgGroup { Hr = 80 } }));
        Assert.Equal("{\"type\":\"query\",\"id\":\"1f2e\",\"pathology\":\"ecg42200\",\"revision\":\"0\",\"hash\":\"3af9c1e0b2d4e5f6\"}",
            TcpProtocol.Encode(new TcpMessage.QueryCommand { Id = "1f2e", Pathology = "ecg42200", Revision = "0", Hash = "3af9c1e0b2d4e5f6" }));
    }

    [Fact]
    public void Encoder_EscapesNonAscii()
    {
        var json = TcpProtocol.Encode(new TcpMessage.PatientInfoMessage { Name = "Иванов" });
        Assert.Contains("\\u0418", json);
        Assert.True(json.All(c => c < 128));
        Assert.Equal("Иванов", ((TcpMessage.PatientInfoMessage)TcpProtocol.Decode(json)).Name);
    }

    [Fact]
    public void Verdict_EchoesIdAndHasNoType()
    {
        Assert.Equal("{\"id\":\"1f2e\",\"status\":\"ok\"}", TcpProtocol.EncodeVerdict("1f2e", TcpProtocol.StatusOk));
        Assert.Equal("{\"status\":\"no_data\"}", TcpProtocol.EncodeVerdict(null, TcpProtocol.StatusNoData));
    }

    [Fact]
    public void Decode_IgnoresUnknownKeys_AcceptsNumericStrings_TreatsNullAsMissing()
    {
        var v = (TcpMessage.VitalsMessage)TcpProtocol.Decode(
            "{\"type\":\"vitals\",\"future\":{\"x\":1},\"heart\":{\"rate\":\"120\"},\"spo2\":\"93.5\",\"etco2\":null,\"pressure\":[\"70\",40]}");
        Assert.Equal(120, v.HeartRate);
        Assert.Equal(93.5, v.Spo2);
        Assert.Null(v.EtCo2);
        Assert.Equal(70, v.BpSystolic);
        Assert.Equal(40, v.BpDiastolic);
        Assert.Null(v.RespRate);

        var q = (TcpMessage.QueryCommand)TcpProtocol.Decode("{\"type\":\"query\",\"id\":null,\"pathology\":\"x\",\"hash\":null}");
        Assert.Null(q.Id);
        Assert.Null(q.Hash);

        var s = (TcpMessage.MonitorSettingsMessage)TcpProtocol.Decode("{\"type\":\"monitor_settings\",\"frozen\":\"true\",\"clock_24h\":1,\"alarm_volume\":\"6\"}");
        Assert.True(s.Frozen);
        Assert.True(s.Clock24h);
        Assert.Equal(6, s.AlarmVolume);
    }

    [Fact]
    public void Decode_LenientForms()
    {
        Assert.IsType<TcpMessage.StopCommand>(TcpProtocol.Decode("{\"type\":\"STOP\"}"));
        Assert.IsType<TcpMessage.QueryCommand>(TcpProtocol.Decode("{\"type\":\"query\",\"pathology\":\"x\",}"));

        // NeoCryBaby fallbacks and Russian breath types.
        var v = (TcpMessage.VitalsMessage)TcpProtocol.Decode(
            "{\"type\":\"vitals\",\"heart\":{\"heart_rate\":150},\"breath\":{\"breath_rate\":50,\"breath_type\":\"качели\"}}");
        Assert.Equal(150, v.HeartRate);
        Assert.Equal(50, v.RespRate);
        Assert.Equal("seesaw", v.BreathType);

        // EcgEmulator-style start with the pathology at the top level.
        var start = (TcpMessage.StartCommand)TcpProtocol.Decode("{\"type\":\"start\",\"pathology\":\"ecg00001\",\"sampleRate\":500}");
        Assert.Equal("ecg00001", start.Pathology);
        Assert.True(start.IsEcgStart);

        // start.params values that are not strings keep their JSON text.
        start = (TcpMessage.StartCommand)TcpProtocol.Decode("{\"type\":\"start\",\"params\":{\"n\":5,\"b\":true}}");
        Assert.Equal("5", start.Params["n"]);
        Assert.Equal("true", start.Params["b"]);
        Assert.False(start.IsEcgStart);

        // Shorthand "spo2": 97 and a named capnogram shape in parameters.
        var p = (Pm)TcpProtocol.Decode("{\"type\":\"parameters\",\"spo2\":97,\"co2\":{\"shape\":\"shark_fin\"}}");
        Assert.Equal(97, p.Spo2!.Value);
        Assert.Equal(1, p.Co2!.Shape);

        // patient_info fields accepted at the top level too.
        var info = (TcpMessage.PatientInfoMessage)TcpProtocol.Decode("{\"type\":\"patient_info\",\"name\":\"X\",\"category\":\"neonatal\"}");
        Assert.Equal("X", info.Name);

        // cpr without the nested object; active defaults to true.
        var cpr = (TcpMessage.CprMessage)TcpProtocol.Decode("{\"type\":\"cpr\",\"ratePerMin\":100}");
        Assert.True(cpr.Active);
        Assert.Equal(100, cpr.RatePerMin);
    }

    [Fact]
    public void Decode_Rhythm_NormalizesLeadTokens_SkipsUnknownLeads_AcceptsStringSamples()
    {
        var r = (TcpMessage.RhythmMessage)TcpProtocol.Decode(
            "{\"type\":\"rhythm\",\"pathology\":\"p\",\"leads\":{\"ii\":[1,\"2\",3.4],\"AVR\":[5],\"MLII\":[9]}}");
        Assert.Equal(new[] { 1, 2, 3 }, r.Leads[EcgLead.II]);
        Assert.Equal(new[] { 5 }, r.Leads[EcgLead.aVR]);
        Assert.Equal(2, r.Leads.Count);
        Assert.Null(r.SampleRate);
    }

    [Fact]
    public void Decode_GoldenFramesFromTheOtherApps()
    {
        // CardioSimulator (Win\docs\tcp-protocol.md)
        var start = (TcpMessage.StartCommand)TcpProtocol.Decode(
            "{\"type\":\"start\",\"id\":\"9\",\"sampleRate\":500,\"params\":{\"pathology\":\"ecg42200\",\"name\":\"Sinus rhythm\"}}");
        Assert.Equal("ecg42200", start.Pathology);
        Assert.Equal("Sinus rhythm", start.Name);
        var ack = (TcpMessage.AckMessage)TcpProtocol.Decode(
            "{\"uid\":null,\"type\":\"ack\",\"id\":\"2dbf9f20-c81b-4f5c-8328-15d204ee4cdc\",\"filename\":\"manifest.txt\",\"status\":null,\"size\":119538}");
        Assert.Equal(119538, ack.Size);
        Assert.Null(ack.Status);
        Assert.Null(ack.Uid);

        // NeoCryBaby (docs/tcp_protocol.md)
        var vitals = (TcpMessage.VitalsMessage)TcpProtocol.Decode(
            "{\"type\":\"vitals\",\"elapsedMs\":15000,\"heart\":{\"rate\":135,\"heart_rate\":135},\"pressure\":[65,42],\"breath\":{\"rate\":45,\"breath_rate\":45,\"breath_type\":\"full\"},\"spo2\":92.8,\"etco2\":38,\"t_body\":36.6}");
        Assert.Equal(15000, vitals.ElapsedMs);
        Assert.Equal(36.6, vitals.TempBody);
        var clinical = (TcpMessage.ClinicalStateMessage)TcpProtocol.Decode(
            "{\"type\":\"clinical_state\",\"patient_data\":{\"age\":0.5,\"weight\":3.2,\"height\":50,\"gender\":0},\"cvp\":4,\"CO\":0.5,\"icp\":5,\"breath\":{\"lung\":[1,1]},\"ventilation\":{\"peep\":4,\"tv\":20,\"fio2\":21},\"gcs\":{\"total\":15}}");
        Assert.Equal(0.5, clinical.AgeHours);
        Assert.Equal(0.5, clinical.CardiacOutput);
        Assert.Equal(20, clinical.TidalVolume);
        var config = (TcpMessage.MonitorConfigMessage)TcpProtocol.Decode(
            "{\"type\":\"monitor_config\",\"ecg\":{\"amplitude_mv\":1.5},\"pleth\":{\"perfusion_index\":2.4},\"capno\":{\"waveform_shape\":1},\"resp\":{\"waveform_type\":2,\"tidal_volume_est\":35}}");
        Assert.Equal(1, config.CapnoWaveformShape);
        var ev = (TcpMessage.EventMessage)TcpProtocol.Decode(
            "{\"type\":\"event\",\"category\":\"Medication\",\"message\":\"Drug given: Adrenaline (0.03 mg)\",\"offsetMs\":24000,\"value\":0.032,\"tag\":\"adrenaline\"}");
        Assert.Equal("adrenaline", ev.Tag);
        var sensors = (TcpMessage.SensorsRequestCommand)TcpProtocol.Decode(
            "{\"type\":\"sensors_request\",\"id\":\"e8e60f32-b365-49a3-b26b-85ac84026cad\",\"sensors\":[\"lidar\",\"press\"]}");
        Assert.Equal(new[] { "lidar", "press" }, sensors.Sensors);
    }

    [Fact]
    public void Decode_Errors_KeepCardioSimulatorWording_AndExposeTheEnvelope()
    {
        var bad = Assert.Throws<TcpProtocolException>(() => TcpProtocol.Decode("{not json"));
        Assert.StartsWith("Invalid JSON:", bad.Message);

        Assert.StartsWith("Invalid JSON:", Assert.Throws<TcpProtocolException>(() => TcpProtocol.Decode("[1,2]")).Message);
        Assert.Equal("Missing required field: type", Assert.Throws<TcpProtocolException>(() => TcpProtocol.Decode("{\"id\":\"x\"}")).Message);

        var unknown = Assert.Throws<TcpProtocolException>(() => TcpProtocol.Decode("{\"type\":\"command\",\"id\":\"7\"}"));
        Assert.Equal("Unknown message type: command", unknown.Message);
        Assert.True(unknown.IsUnknownType);
        Assert.Equal("7", unknown.MessageId);

        var missing = Assert.Throws<TcpProtocolException>(() => TcpProtocol.Decode("{\"type\":\"query\",\"id\":\"8\"}"));
        Assert.Equal("Missing required field: pathology", missing.Message);
        Assert.Equal("query", missing.MessageType);
        Assert.Equal("8", missing.MessageId);
        Assert.False(missing.IsUnknownType);

        Assert.Equal("Field 'size' must be non-negative",
            Assert.Throws<TcpProtocolException>(() => TcpProtocol.Decode("{\"type\":\"upload\",\"filename\":\"a\",\"size\":-1}")).Message);
        Assert.Null(TcpProtocol.DecodeOrNull("garbage"));
    }

    [Fact]
    public void Decode_FromBytes_MatchesDecodeFromString()
    {
        const string json = "{\"type\":\"ping\",\"id\":\"x\"}";
        var fromBytes = TcpProtocol.Decode(new ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes(json)));
        Assert.Equal(TcpProtocol.Encode(TcpProtocol.Decode(json)), TcpProtocol.Encode(fromBytes));
        Assert.Equal(TcpProtocol.Encode(fromBytes) + "\n", Encoding.ASCII.GetString(TcpProtocol.EncodeLine(fromBytes)));
    }

    [Fact]
    public void WaveformHash_MatchesCardioSimulatorAlgorithm()
    {
        // Reference values computed independently with tools/pv_send.py (waveform_hash).
        var leads = new Dictionary<EcgLead, int[]>
        {
            [EcgLead.II] = new[] { 1024, 1030, 900, -5 },
            [EcgLead.I] = new[] { 1000, 1001 },
            [EcgLead.aVR] = new[] { 7 },
            [EcgLead.V1] = new[] { 2047 },
        };
        Assert.Equal("5d47ed59ace9efdd", WaveformHash.Compute(leads));
        Assert.Equal("cbf29ce484222325", WaveformHash.Compute(new Dictionary<EcgLead, int[]>()));
    }
}
