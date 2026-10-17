using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using PatientVision.Core.Domain;
using PatientVision.Core.Network;
using static PatientVision.Core.Tests.Network.NetTestSupport;

namespace PatientVision.Core.Tests.Network;

/// <summary>The server over real loopback sockets.</summary>
public class MonitorTcpServerTests
{
    private static JsonElement Json(string line) => JsonDocument.Parse(line).RootElement.Clone();

    private static string RhythmJson(string id, string pathology, int samplesPerLead, int leadCount = 12)
    {
        var sb = new StringBuilder();
        sb.Append("{\"type\":\"rhythm\",\"id\":\"").Append(id).Append("\",\"pathology\":\"").Append(pathology)
          .Append("\",\"revision\":\"0\",\"sampleRate\":500,\"leads\":{");
        for (var l = 0; l < leadCount; l++)
        {
            if (l > 0) sb.Append(',');
            sb.Append('"').Append(EcgLeads.ToToken((EcgLead)l)).Append("\":[");
            for (var i = 0; i < samplesPerLead; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(1024 + (i * 7 + l) % 400 - 200);
            }
            sb.Append(']');
        }
        return sb.Append("}}").ToString();
    }

    private static TcpMessage.RhythmMessage DecodeRhythm(string json) => (TcpMessage.RhythmMessage)TcpProtocol.Decode(json);

    [Fact]
    public async Task CardioSimulatorFlow_QueryNoData_Rhythm_RepeatQueryOk_StartEchoesId_TimeAndStopSilent()
    {
        var (server, port) = StartServer();
        await using var owned = server;
        var inbox = Collect(server);
        await using var c = await LineClient.ConnectAsync(port);

        var rhythm = RhythmJson("r1", "ecg42200", 50);
        var hash = WaveformHash.Compute(DecodeRhythm(rhythm).Leads);

        await c.SendLineAsync("{\"type\":\"time\",\"id\":\"t1\",\"datetime\":\"2026-09-17T13:35:12.345+03:00\"}");
        await c.SendLineAsync($"{{\"type\":\"query\",\"id\":\"q1\",\"pathology\":\"ecg42200\",\"revision\":\"0\",\"hash\":\"{hash}\"}}");
        // The first line back must be the query's verdict: time got no reply.
        Assert.Equal("{\"id\":\"q1\",\"status\":\"no_data\"}", await c.ReadLineAsync());

        await c.SendLineAsync(rhythm);
        Assert.Equal("{\"id\":\"r1\",\"status\":\"ok\"}", await c.ReadLineAsync());
        Assert.True(server.Cache.Contains("ecg42200", hash));

        await c.SendLineAsync($"{{\"type\":\"query\",\"id\":\"q2\",\"pathology\":\"ecg42200\",\"revision\":\"0\",\"hash\":\"{hash}\"}}");
        Assert.Equal("{\"id\":\"q2\",\"status\":\"ok\"}", await c.ReadLineAsync());

        // An edited rhythm (new hash) misses the cache again.
        await c.SendLineAsync("{\"type\":\"query\",\"id\":\"q3\",\"pathology\":\"ecg42200\",\"hash\":\"0000000000000000\"}");
        Assert.Equal("{\"id\":\"q3\",\"status\":\"no_data\"}", await c.ReadLineAsync());

        await c.SendLineAsync("{\"type\":\"start\",\"id\":\"s1\",\"sampleRate\":500,\"params\":{\"pathology\":\"ecg42200\",\"name\":\"Sinus rhythm\"}}");
        Assert.Equal("{\"id\":\"s1\",\"status\":\"ok\"}", await c.ReadLineAsync());

        await c.SendLineAsync("{\"type\":\"stop\",\"id\":\"x1\"}");
        await c.ExpectSilenceAsync();

        // Unknown type: no reply, connection kept.
        await c.SendLineAsync("{\"type\":\"command\",\"id\":\"u1\",\"name\":\"foo\"}");
        await c.ExpectSilenceAsync();
        await c.SendLineAsync("{\"type\":\"query\",\"id\":\"q4\",\"pathology\":\"nope\"}");
        Assert.Equal("{\"id\":\"q4\",\"status\":\"no_data\"}", await c.ReadLineAsync());

        var start = await inbox.WaitForAsync(m => m.Message is TcpMessage.StartCommand, "start event");
        Assert.Equal(TcpDialect.Ecg, start.Dialect);
        Assert.False(start.Relayed);
        Assert.Contains(inbox.Items, m => m.Message is TcpMessage.TimeMessage);
        Assert.Equal(TcpDialect.Ecg, Assert.Single(server.Status.Sessions).Dialect);
    }

    [Fact]
    public async Task EcgSession_NeverGetsUnsolicitedFrames_EvenForCommandsWithIds()
    {
        var (server, port) = StartServer();
        await using var owned = server;
        await using var c = await LineClient.ConnectAsync(port);

        await c.SendLineAsync("{\"type\":\"time\",\"id\":\"t\",\"datetime\":\"x\"}");
        await c.SendLineAsync("{\"type\":\"vitals\",\"id\":\"v\",\"heart\":{\"rate\":80}}");
        await c.SendLineAsync("{\"type\":\"parameters\",\"id\":\"p\",\"ecg\":{\"hr\":80}}");
        await c.SendLineAsync("{\"type\":\"upload\",\"filename\":\"other.bin\",\"size\":0}");
        await c.ExpectSilenceAsync();
        Assert.Equal(0, server.Broadcast(new TcpMessage.MonitorEventMessage { Kind = "alarm_raised" }));
        await c.ExpectSilenceAsync();

        // Requests with their own reply type are still answered (no status key in them).
        await c.SendLineAsync("{\"type\":\"ping\",\"id\":\"pg\"}");
        var pong = Json(await c.ReadLineAsync());
        Assert.Equal("pong", pong.GetProperty("type").GetString());
        Assert.False(pong.TryGetProperty("status", out _));
    }

    [Fact]
    public async Task Upload_RawBytesFollowedByQueryInTheSamePacket()
    {
        var (server, port) = StartServer();
        await using var owned = server;
        await using var c = await LineClient.ConnectAsync(port);

        const string manifest = "version:1.0\nbaseline:1024\nlead_order:I,II,III,aVR,aVL,aVF,V1,V2,V3,V4,V5,V6\npathologies:2\n\n" +
                                "pathology:ecg00100;leads:12;title:Sinus Rhythm;group:sinus;acronym:SR\n" +
                                "pathology:ecg00200;leads:12;title:Atrial flutter;acronym:AF,ARHY\n";
        var payload = Encoding.UTF8.GetBytes(manifest);
        var packet = Encoding.UTF8.GetBytes($"{{\"type\":\"upload\",\"id\":\"up1\",\"filename\":\"manifest.txt\",\"size\":{payload.Length}}}\n")
            .Concat(payload)
            .Concat(Encoding.UTF8.GetBytes("{\"type\":\"query\",\"id\":\"q1\",\"pathology\":\"ecg00100\",\"hash\":\"abc\"}\n"))
            .ToArray();
        await c.SendAsync(packet);

        var ack = Json(await c.ReadLineAsync());
        Assert.Equal("ack", ack.GetProperty("type").GetString());
        Assert.Equal("up1", ack.GetProperty("id").GetString());
        Assert.Equal(payload.Length, ack.GetProperty("bytes").GetInt32());
        Assert.False(ack.TryGetProperty("status", out _)); // never a verdict
        Assert.Equal("{\"id\":\"q1\",\"status\":\"no_data\"}", await c.ReadLineAsync());

        Assert.Equal(2, server.Cache.Catalog.Count);
        Assert.True(server.Cache.Catalog.TryGet("ecg00200", out var entry));
        Assert.Equal(new[] { "AF", "ARHY" }, entry.Acronyms);
        Assert.Contains(server.TrafficLog.Snapshot(), e => e.Kind == "payload" && e.ByteCount == payload.Length);
    }

    [Fact]
    public async Task LinesSplitAcrossReads_AndCrLfFraming()
    {
        var (server, port) = StartServer();
        await using var owned = server;
        await using var c = await LineClient.ConnectAsync(port);

        await c.SendAsync("{\"type\":\"query\",\"id\":");
        await Task.Delay(50);
        await c.SendAsync("\"a\",\"pathology\"");
        await Task.Delay(50);
        await c.SendAsync(":\"x\"}\n");
        Assert.Equal("{\"id\":\"a\",\"status\":\"no_data\"}", await c.ReadLineAsync());

        await c.SendAsync("{\"type\":\"query\",\"id\":\"b\",\"pathology\":\"x\"}\r\n{\"type\":\"query\",\"id\":\"c\",\"pathology\":\"x\"}\r\n");
        Assert.Equal("{\"id\":\"b\",\"status\":\"no_data\"}", await c.ReadLineAsync());
        Assert.Equal("{\"id\":\"c\",\"status\":\"no_data\"}", await c.ReadLineAsync());
    }

    [Fact]
    public async Task FiveMegabyteRhythmLine_IsCachedAndAcknowledged()
    {
        var (server, port) = StartServer();
        await using var owned = server;
        var inbox = Collect(server);
        await using var c = await LineClient.ConnectAsync(port);

        var rhythm = RhythmJson("big", "ecg_big", 95_000);
        Assert.True(rhythm.Length > 5_000_000, $"line is {rhythm.Length} bytes");
        await c.SendLineAsync(rhythm);
        Assert.Equal("{\"id\":\"big\",\"status\":\"ok\"}", await c.ReadLineAsync(TimeSpan.FromSeconds(20)));

        Assert.True(server.Cache.TryGet("ecg_big", out var cached));
        Assert.Equal(12, cached.Leads.Count);
        Assert.Equal(95_000, cached.SampleCount);
        var received = await inbox.WaitForAsync(m => m.Message is TcpMessage.RhythmMessage, "rhythm event");
        Assert.Equal(95_000, ((TcpMessage.RhythmMessage)received.Message).Leads[EcgLead.V6].Length);
        var logged = server.TrafficLog.Snapshot().First(e => e.Kind == "rhythm");
        Assert.True(logged.PayloadTruncated);
        Assert.Equal(rhythm.Length + 1, logged.ByteCount);
    }

    [Fact]
    public async Task NeoCryBabyDialect_VitalsRaiseMessageReceived_AcksOnlyWithId()
    {
        var (server, port) = StartServer();
        await using var owned = server;
        server.StatusProvider = () => MonitorStatusSnapshot.Default with { BatteryPercent = 42 };
        var inbox = Collect(server);
        await using var c = await LineClient.ConnectAsync(port);

        await c.SendLineAsync("{\"type\":\"start\",\"intervalMs\":1000}");
        await c.SendLineAsync("{\"type\":\"vitals\",\"heart\":{\"rate\":155,\"heart_rate\":155},\"pressure\":[75,50],\"breath\":{\"rate\":55,\"breath_rate\":55,\"breath_type\":\"full\"},\"spo2\":90,\"etco2\":38,\"t_body\":36.6}");
        await c.SendLineAsync("{\"type\":\"clinical_state\",\"cvp\":4}");
        await c.ExpectSilenceAsync();

        var vitals = await inbox.WaitForAsync(m => m.Message is TcpMessage.VitalsMessage, "vitals event");
        Assert.Equal(TcpDialect.Patient, vitals.Dialect);
        Assert.Equal(155, ((TcpMessage.VitalsMessage)vitals.Message).HeartRate);
        Assert.Equal("127.0.0.1", vitals.Peer.Split(':')[0]);
        Assert.Equal(port, vitals.LocalPort);

        await c.SendLineAsync("{\"type\":\"start\",\"id\":\"s\",\"intervalMs\":1000}");
        var ack = Json(await c.ReadLineAsync());
        Assert.Equal("ack", ack.GetProperty("type").GetString());
        Assert.Equal("s", ack.GetProperty("id").GetString());
        Assert.Equal("started", ack.GetProperty("status").GetString());
        Assert.True(ack.GetProperty("ok").GetBoolean());

        await c.SendLineAsync("{\"type\":\"stop\",\"id\":\"x\"}");
        Assert.Equal("stopped", Json(await c.ReadLineAsync()).GetProperty("status").GetString());
        await c.SendLineAsync("{\"type\":\"stop\"}");
        await c.ExpectSilenceAsync();

        await c.SendLineAsync("{\"type\":\"cpr\",\"id\":\"c1\",\"cpr\":{\"active\":true,\"ratePerMin\":110}}");
        Assert.Equal("ok", Json(await c.ReadLineAsync()).GetProperty("status").GetString());

        await c.SendLineAsync("{\"type\":\"battery_request\",\"id\":\"e8e60f32-b365-49a3-b26b-85ac84026cad\"}");
        var battery = Json(await c.ReadLineAsync());
        Assert.Equal("battery", battery.GetProperty("type").GetString());
        Assert.Equal("e8e60f32-b365-49a3-b26b-85ac84026cad", battery.GetProperty("id").GetString());
        Assert.Equal(42, battery.GetProperty("percent").GetDouble());

        await c.SendLineAsync("{\"type\":\"sensors_request\",\"id\":\"s2\",\"sensors\":[\"lidar\",\"press\"]}");
        var sensors = Json(await c.ReadLineAsync());
        Assert.Equal("sensors", sensors.GetProperty("type").GetString());
        Assert.Empty(sensors.GetProperty("values").EnumerateObject());
    }

    [Fact]
    public async Task PatientVisionDialect_HelloWelcome_PingPong_Status_Acks_Errors_Broadcast()
    {
        var (server, port) = StartServer();
        await using var owned = server;
        server.StatusProvider = () => MonitorStatusSnapshot.FromState(new MonitorState());
        await using var c = await LineClient.ConnectAsync(port);
        await using var quiet = await LineClient.ConnectAsync(port);

        await c.SendLineAsync("{\"type\":\"hello\",\"id\":\"h\",\"app\":\"pv_send\",\"protocol\":\"pv-1\",\"capabilities\":[\"events\"]}");
        var welcome = Json(await c.ReadLineAsync());
        Assert.Equal("welcome", welcome.GetProperty("type").GetString());
        Assert.Equal("h", welcome.GetProperty("id").GetString());
        Assert.Equal("pv-1", welcome.GetProperty("protocol").GetString());
        Assert.Equal("PatientVision", welcome.GetProperty("app").GetString());
        Assert.Contains(port, welcome.GetProperty("ports").EnumerateArray().Select(p => p.GetInt32()));

        await quiet.SendLineAsync("{\"type\":\"hello\",\"id\":\"h2\"}");
        Assert.Equal("welcome", Json(await quiet.ReadLineAsync()).GetProperty("type").GetString());

        await c.SendLineAsync("{\"type\":\"ping\",\"id\":\"p\"}");
        Assert.Equal("pong", Json(await c.ReadLineAsync()).GetProperty("type").GetString());

        await c.SendLineAsync("{\"type\":\"monitor_status_request\",\"id\":\"st\"}");
        var status = Json(await c.ReadLineAsync());
        Assert.Equal("monitor_status", status.GetProperty("type").GetString());
        Assert.True(status.GetProperty("running").GetBoolean());
        Assert.Equal(60, status.GetProperty("hr").GetDouble());
        Assert.Equal("sinus", status.GetProperty("rhythm").GetString());
        Assert.Equal(2, status.GetProperty("clients").GetInt32());
        Assert.False(status.TryGetProperty("status", out _));

        await c.SendLineAsync("{\"type\":\"parameters\",\"id\":\"pm\",\"ecg\":{\"hr\":90}}");
        var ack = Json(await c.ReadLineAsync());
        Assert.Equal("pm", ack.GetProperty("id").GetString());
        Assert.Equal("ok", ack.GetProperty("status").GetString());
        await c.SendLineAsync("{\"type\":\"parameters\",\"ecg\":{\"hr\":91}}");
        await c.ExpectSilenceAsync();

        // A broken frame with a readable id is reported to a PatientVision client; bad JSON keeps the connection.
        await c.SendLineAsync("{\"type\":\"event\",\"id\":\"ev\"}");
        var error = Json(await c.ReadLineAsync());
        Assert.False(error.GetProperty("ok").GetBoolean());
        Assert.Equal("error", error.GetProperty("status").GetString());
        await c.SendLineAsync("{this is not json");
        await c.ExpectSilenceAsync();
        Assert.Contains(server.TrafficLog.Snapshot(), e => e.Kind == "invalid" && e.IsError);

        Assert.Equal(1, server.Broadcast(new TcpMessage.MonitorEventMessage { Kind = "alarm_raised", Code = "HR_HIGH", Priority = "medium" }));
        var pushed = Json(await c.ReadLineAsync());
        Assert.Equal("monitor_event", pushed.GetProperty("type").GetString());
        Assert.False(pushed.TryGetProperty("status", out _));
        await quiet.ExpectSilenceAsync();
    }

    [Fact]
    public async Task StatusChanged_ReportsSessionsAndDialects()
    {
        var (server, port) = StartServer();
        await using var owned = server;
        MonitorServerStatus? last = null;
        server.StatusChanged += s => last = s;
        await using (var c = await LineClient.ConnectAsync(port))
        {
            await c.SendLineAsync("{\"type\":\"vitals\",\"heart\":{\"rate\":80}}");
            await WaitUntilAsync(() => last?.Sessions.SingleOrDefault()?.Dialect == TcpDialect.Patient, "patient session");
            Assert.True(last!.Listening);
            Assert.Equal(1, last.ConnectedClients);
            var link = new LinkStatus();
            last.ApplyTo(link);
            Assert.True(link.Listening);
            Assert.Equal(1, link.ConnectedClients);
            Assert.False(string.IsNullOrEmpty(last.Describe()));
        }
        await WaitUntilAsync(() => last?.ConnectedClients == 0, "disconnect");
    }

    [Fact]
    public async Task MultiplePorts_BusyPortIsReported_OthersServe()
    {
        var busy = new TcpListener(IPAddress.Any, 0);
        busy.Start();
        try
        {
            var busyPort = ((IPEndPoint)busy.LocalEndpoint).Port;
            var free1 = FreePort();
            var free2 = FreePort();
            await using var server = new MonitorTcpServer(new MonitorServerOptions { Ports = new[] { free1, busyPort, free2 } });
            var status = server.Start();

            Assert.Equal(3, status.Ports.Count);
            var failed = status.Ports.Single(p => p.Port == busyPort);
            Assert.False(failed.Listening);
            Assert.False(string.IsNullOrEmpty(failed.Error));
            Assert.True(status.Ports.Single(p => p.Port == free1).Listening);
            Assert.True(status.Ports.Single(p => p.Port == free2).Listening);
            Assert.Contains(server.TrafficLog.Snapshot(), e => e.Event == TcpTrafficEvent.Listening && e.IsError);

            foreach (var port in new[] { free1, free2 })
            {
                await using var c = await LineClient.ConnectAsync(port);
                await c.SendLineAsync("{\"type\":\"query\",\"id\":\"q\",\"pathology\":\"x\"}");
                Assert.Equal("{\"id\":\"q\",\"status\":\"no_data\"}", await c.ReadLineAsync());
            }
            await WaitUntilAsync(() => server.Status.ConnectedClients == 0, "clients gone");
        }
        finally
        {
            busy.Stop();
        }
    }

    [Fact]
    public async Task OverlongLine_DropsTheConnection()
    {
        var (server, port) = StartServer(new MonitorServerOptions { Ports = new[] { 0 }, BindAddress = IPAddress.Loopback, MaxLineBytes = 1024 });
        await using var owned = server;
        await using var c = await LineClient.ConnectAsync(port);
        await c.SendAsync(new string('x', 4000));
        await c.WaitClosedAsync();
        Assert.Contains(server.TrafficLog.Snapshot(), e => e.Event == TcpTrafficEvent.ReceiveOverflow);
    }

    [Fact]
    public async Task OversizedUpload_ClosesTheSession()
    {
        var (server, port) = StartServer(new MonitorServerOptions { Ports = new[] { 0 }, BindAddress = IPAddress.Loopback, MaxUploadBytes = 10 });
        await using var owned = server;
        await using var c = await LineClient.ConnectAsync(port);
        await c.SendLineAsync("{\"type\":\"upload\",\"id\":\"u\",\"filename\":\"manifest.txt\",\"size\":11}");
        await c.WaitClosedAsync();
    }

    [Fact]
    public async Task StopAsync_ClosesClientsAndPorts()
    {
        var (server, port) = StartServer();
        await using var c = await LineClient.ConnectAsync(port);
        await WaitUntilAsync(() => server.Status.ConnectedClients == 1, "client");
        await server.StopAsync();
        await c.WaitClosedAsync();
        Assert.False(server.IsRunning);
        Assert.False(server.Status.Running);
        await Assert.ThrowsAnyAsync<SocketException>(async () =>
        {
            using var probe = new TcpClient();
            await probe.ConnectAsync(IPAddress.Loopback, port);
        });
    }
}
