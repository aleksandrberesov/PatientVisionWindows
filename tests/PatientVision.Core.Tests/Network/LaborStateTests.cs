using System.Text.Json;
using PatientVision.Core.Domain;
using PatientVision.Core.Network;
using static PatientVision.Core.Tests.Network.NetTestSupport;

namespace PatientVision.Core.Tests.Network;

/// <summary>
/// MatrSim Labor drives PatientVision with the robot protocol. Its <c>labor_state</c> and <c>actions_request</c> frames
/// used to be dropped as "Unknown message type" (tester log, 2026-11-25: the link showed Connected, nothing synced, every
/// log row was an error).
/// </summary>
public sealed class LaborStateTests
{
    private static readonly RhythmCache Cache = new();

    private const string TesterFrame =
        "{\"type\":\"labor_state\",\"id\":\"6759412b-7679-42a9-aace-cf7754b04975/2\",\"seq\":2,\"elapsedMs\":2000,\"speed\":1," +
        "\"maternal\":{\"hr\":118,\"rr\":22,\"ecgRhythm\":\"sinus\",\"breathing\":\"full\"},\"fetal\":{\"born\":false,\"fhr\":142}," +
        "\"contractions\":{\"frequency\":4,\"amplitude\":60,\"tone\":12,\"phase\":0.5},\"labor\":{\"dilation\":7.5,\"station\":-1}," +
        "\"complications\":[\"shoulder\"]}";

    private static JsonElement Json(string line) => JsonDocument.Parse(line).RootElement.Clone();

    [Fact]
    public void Decode_ReadsTheMaternalAndFetalFields_IgnoresTheRest()
    {
        var m = Assert.IsType<TcpMessage.LaborStateMessage>(TcpProtocol.Decode(TesterFrame));
        Assert.Equal("6759412b-7679-42a9-aace-cf7754b04975/2", m.Id);
        Assert.Equal(2, m.Seq);
        Assert.Equal(2000, m.ElapsedMs);
        Assert.Equal(118, m.MaternalHr);
        Assert.Equal(22, m.MaternalRr);
        Assert.Equal("sinus", m.MaternalEcgRhythm);
        Assert.Equal(142, m.FetalHr);
    }

    [Fact]
    public void Decode_EmptyState_IsAllNulls()
    {
        var m = Assert.IsType<TcpMessage.LaborStateMessage>(TcpProtocol.Decode("{\"type\":\"labor_state\"}"));
        Assert.Null(m.MaternalHr);
        Assert.Null(m.MaternalRr);
        Assert.Null(m.MaternalEcgRhythm);
        Assert.Null(m.FetalHr);
    }

    [Fact]
    public void ActionsRequest_DecodesAfter_AndTheReplyListsNoEvents()
    {
        var request = Assert.IsType<TcpMessage.ActionsRequestCommand>(
            TcpProtocol.Decode("{\"type\":\"actions_request\",\"id\":\"23c891dd-63bf-4d33-9149-c5a313e7d7f9\",\"after\":0}"));
        Assert.Equal(0, request.After);
        Assert.Equal(
            "{\"type\":\"actions\",\"id\":\"23c891dd-63bf-4d33-9149-c5a313e7d7f9\",\"events\":[]}",
            TcpProtocol.Encode(new TcpMessage.ActionsMessage { Id = request.Id }));
    }

    [Theory]
    [InlineData("sinus", EcgRhythm.Sinus)]
    [InlineData("svt", EcgRhythm.Svt)]
    [InlineData("vt", EcgRhythm.VentricularTachycardia)]
    [InlineData("vf", EcgRhythm.VentricularFibrillation)]
    [InlineData("asystole", EcgRhythm.Asystole)]
    [InlineData("af", EcgRhythm.AtrialFibrillation)]
    [InlineData(" AF ", EcgRhythm.AtrialFibrillation)]
    public void ParseLaborRhythm_MapsEveryNameTheLaborAppSends(string wire, EcgRhythm expected) =>
        Assert.Equal(expected, WireNames.ParseLaborRhythm(wire));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("recorded")]
    [InlineData("nonsense")]
    public void ParseLaborRhythm_RejectsWhatItCannotDraw(string? wire) => Assert.Null(WireNames.ParseLaborRhythm(wire));

    [Fact]
    public void Apply_SetsHeartPulseRespirationAndRhythm()
    {
        var state = new MonitorState();
        var result = new MonitorStateApplier().Apply(state, new TcpMessage.LaborStateMessage
        {
            MaternalHr = 150,
            MaternalRr = 28,
            MaternalEcgRhythm = "svt",
        }, Cache);

        Assert.True(result.StateChanged);
        Assert.Equal(150, state.Ecg.HeartRate);
        Assert.Equal(150, state.Spo2.PulseRate);
        Assert.Equal(28, state.Ventilation.RespRate);
        Assert.Equal(28, state.Ventilation.RrMeasured);
        Assert.Equal(28, state.Co2.AwRr);
        Assert.Equal(EcgRhythm.Svt, state.Ecg.Rhythm);
        Assert.True(result.ResetTraces);
    }

    [Fact]
    public void Apply_RepeatedSnapshot_DoesNotResetTheTraces()
    {
        var state = new MonitorState();
        var applier = new MonitorStateApplier();
        var frame = new TcpMessage.LaborStateMessage { MaternalHr = 118, MaternalRr = 22, MaternalEcgRhythm = "vt" };

        Assert.True(applier.Apply(state, frame, Cache).ResetTraces);
        Assert.False(applier.Apply(state, frame, Cache).ResetTraces);
        Assert.Equal(EcgRhythm.VentricularTachycardia, state.Ecg.Rhythm);
    }

    [Fact]
    public void Apply_AbsentFieldsKeepTheCurrentValues_AndOutOfRangeIsClamped()
    {
        var state = new MonitorState();
        var hr = state.Ecg.HeartRate;
        var applier = new MonitorStateApplier();

        var none = applier.Apply(state, new TcpMessage.LaborStateMessage { FetalHr = 142 }, Cache);
        Assert.False(none.StateChanged);
        Assert.Equal(hr, state.Ecg.HeartRate);

        applier.Apply(state, new TcpMessage.LaborStateMessage { MaternalHr = 9999, MaternalRr = -5 }, Cache);
        Assert.Equal(350, state.Ecg.HeartRate);
        Assert.Equal(0, state.Ventilation.RespRate);
    }

    [Fact]
    public async Task Session_TesterSequence_IsAnsweredAndAppliedWithNoDroppedFrames()
    {
        var (server, port) = StartServer();
        await using var owned = server;
        var inbox = Collect(server);
        await using var c = await LineClient.ConnectAsync(port);

        // The frames in the order the tester's log shows them (docs/testing/логи.txt, 15:16:21).
        await c.SendLineAsync("{\"type\":\"start\",\"id\":\"6759412b-7679-42a9-aace-cf7754b04975\"}");
        Assert.Equal("started", Json(await c.ReadLineAsync()).GetProperty("status").GetString());

        await c.SendLineAsync(TesterFrame);
        await c.SendLineAsync("{\"type\":\"actions_request\",\"id\":\"23c891dd-63bf-4d33-9149-c5a313e7d7f9\",\"after\":0}");
        var actions = Json(await c.ReadLineAsync()); // labor_state is never answered, so this is the first line
        Assert.Equal("actions", actions.GetProperty("type").GetString());
        Assert.Equal("23c891dd-63bf-4d33-9149-c5a313e7d7f9", actions.GetProperty("id").GetString());
        Assert.Empty(actions.GetProperty("events").EnumerateArray());

        await c.SendLineAsync("{\"type\":\"battery_request\",\"id\":\"5692fefd-965f-4795-a35a-26c4145eb361\"}");
        Assert.Equal("battery", Json(await c.ReadLineAsync()).GetProperty("type").GetString());
        await c.ExpectSilenceAsync();

        var labor = await inbox.WaitForAsync(m => m.Message is TcpMessage.LaborStateMessage, "labor_state event");
        Assert.Equal(TcpDialect.Patient, labor.Dialect);
        Assert.Equal(118, ((TcpMessage.LaborStateMessage)labor.Message).MaternalHr);

        var log = server.TrafficLog.Snapshot();
        Assert.DoesNotContain(log, e => e.IsError);
        Assert.DoesNotContain(log, e => e.Kind == "invalid");
        Assert.Contains(log, e => e.Kind == "labor_state" && e.Summary.Contains("hr=118") && e.Summary.Contains("rhythm=sinus"));
    }
}
