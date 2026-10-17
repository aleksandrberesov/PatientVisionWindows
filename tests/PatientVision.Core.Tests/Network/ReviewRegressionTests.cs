using System.Text;
using PatientVision.Core.Domain;
using PatientVision.Core.Network;
using static PatientVision.Core.Tests.Network.NetTestSupport;

namespace PatientVision.Core.Tests.Network;

/// <summary>Regression tests for defects found in the integration review.</summary>
public sealed class ReviewRegressionTests
{
    private static readonly RhythmCache Cache = new();

    [Theory]
    [InlineData("{\"type\":\"alarm\",\"code\":\"\",\"text\":\"x\",\"priority\":\"high\"}")]
    [InlineData("{\"type\":\"alarm\",\"alarm_id\":\"  \",\"priority\":\"high\"}")]
    public void BlankAlarmCode_FallsBackToCustom(string json)
    {
        var result = new MonitorStateApplier().Apply(new MonitorState(), TcpProtocol.Decode(json), Cache);
        Assert.NotNull(result.ForcedAlarm);
        Assert.Equal("CUSTOM", result.ForcedAlarm!.Code);
        Assert.Null(result.ForcedAlarm.AlarmId);
    }

    [Fact]
    public void EcgStop_RestoresHeartRateAndPulseFromBeforeTheRecording()
    {
        var cache = new RhythmCache();
        var samples = Enumerable.Repeat(1024, 1000).ToArray();
        cache.Store(new TcpMessage.RhythmMessage
        {
            Pathology = "ecg00050",
            SampleRate = 500,
            Leads = new Dictionary<EcgLead, int[]> { [EcgLead.I] = samples, [EcgLead.II] = samples },
        });
        var state = new MonitorState();
        var applier = new MonitorStateApplier();

        applier.Apply(state, new TcpMessage.StartCommand
        {
            SampleRate = 500,
            Params = new Dictionary<string, string> { ["pathology"] = "ecg00050", ["name"] = "SVT" },
        }, cache, TcpDialect.Ecg);
        Assert.Equal(EcgRhythm.Recorded, state.Ecg.Rhythm);

        // While the recording plays the host shows the rate measured from it.
        state.Ecg.HeartRate = 190;
        state.Spo2.PulseRate = 190;

        applier.Apply(state, new TcpMessage.StopCommand(), cache, TcpDialect.Ecg);
        Assert.Equal(EcgRhythm.Sinus, state.Ecg.Rhythm);
        Assert.Equal(60, state.Ecg.HeartRate);
        Assert.Equal(60, state.Spo2.PulseRate);
    }

    [Fact]
    public void PatientInfo_AcceptsDocumentedFlatKeys_AndEncodesThem()
    {
        var info = (TcpMessage.PatientInfoMessage)TcpProtocol.Decode(
            "{\"type\":\"patient_info\",\"name\":\"A\",\"weight_kg\":80,\"height_cm\":178}");
        Assert.Equal(80, info.WeightKg);
        Assert.Equal(178, info.HeightCm);
        var legacy = (TcpMessage.PatientInfoMessage)TcpProtocol.Decode(
            "{\"type\":\"patient_info\",\"patient\":{\"weight\":70,\"height\":170}}");
        Assert.Equal(70, legacy.WeightKg);
        Assert.Equal(170, legacy.HeightCm);

        var json = TcpProtocol.Encode(info);
        Assert.Contains("\"weight_kg\":80", json);
        Assert.Contains("\"height_cm\":178", json);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1_000_000_000)]
    public void ImplausibleRhythmSampleRate_IsReplacedByTheDefault(int rate)
    {
        var stored = new RhythmCache().Store(new TcpMessage.RhythmMessage
        {
            Pathology = "p",
            SampleRate = rate,
            Leads = new Dictionary<EcgLead, int[]> { [EcgLead.II] = new int[100] },
        });
        Assert.Equal(RecordedRhythm.DefaultSampleRate, stored.SampleRate);
    }

    [Fact]
    public async Task VitalsWithId_AreNotAcknowledged()
    {
        var (server, port) = StartServer();
        await using var owned = server;
        await using var c = await LineClient.ConnectAsync(port);
        await c.SendLineAsync("{\"type\":\"vitals\",\"id\":\"v1\",\"heart\":{\"rate\":80},\"pressure\":[120,80],\"breath\":{\"rate\":14},\"spo2\":97,\"etco2\":36,\"t_body\":36.8}");
        await c.ExpectSilenceAsync();
        await c.SendLineAsync("{\"type\":\"monitor_config\",\"id\":\"m1\",\"ecg\":{\"amplitude_mv\":1.2}}");
        Assert.Contains("\"id\":\"m1\"", await c.ReadLineAsync());
    }

    [Fact]
    public async Task InvalidUtf8InsideAString_DropsTheFrame_AndKeepsTheSession()
    {
        var (server, port) = StartServer();
        await using var owned = server;
        await using var c = await LineClient.ConnectAsync(port);

        // A cp1251 "Иванов" (0xC8 0xE2 ...) is not UTF-8.
        var bad = Encoding.ASCII.GetBytes("{\"type\":\"patient_info\",\"id\":\"b1\",\"name\":\"")
            .Concat(new byte[] { 0xC8, 0xE2, 0xE0, 0xED, 0xEE, 0xE2 })
            .Concat(Encoding.ASCII.GetBytes("\"}\n"))
            .ToArray();
        await c.SendAsync(bad);
        await c.ExpectSilenceAsync();

        await c.SendLineAsync("{\"type\":\"ping\",\"id\":\"p1\"}");
        Assert.Contains("\"type\":\"pong\"", await c.ReadLineAsync());
    }
}
