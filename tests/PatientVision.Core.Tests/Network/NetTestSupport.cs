using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using PatientVision.Core.Network;

namespace PatientVision.Core.Tests.Network;

/// <summary>Loopback helpers for the socket tests.</summary>
internal static class NetTestSupport
{
    public static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);

    /// <summary>"Nothing more arrives" is checked for this long.</summary>
    public static readonly TimeSpan SilenceWindow = TimeSpan.FromMilliseconds(400);

    public static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    /// <summary>A started server on one ephemeral loopback port.</summary>
    public static (MonitorTcpServer Server, int Port) StartServer(MonitorServerOptions? options = null)
    {
        var server = new MonitorTcpServer(options ?? new MonitorServerOptions { Ports = new[] { 0 }, BindAddress = IPAddress.Loopback });
        var status = server.Start();
        var port = status.Ports.First(p => p.Listening && !p.Relay).Port;
        return (server, port);
    }

    /// <summary>Collects MessageReceived events.</summary>
    public static Inbox Collect(MonitorTcpServer server)
    {
        var inbox = new Inbox();
        server.MessageReceived += inbox.Add;
        return inbox;
    }

    /// <summary>Waits until <paramref name="condition"/> holds (polling), or fails the test.</summary>
    public static async Task WaitUntilAsync(Func<bool> condition, string what, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? ReplyTimeout);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out waiting for " + what);
            await Task.Delay(10);
        }
    }

    internal sealed class Inbox
    {
        private readonly ConcurrentQueue<InboundMessage> _items = new();

        public void Add(InboundMessage m) => _items.Enqueue(m);

        public IReadOnlyList<InboundMessage> Items => _items.ToArray();

        public async Task<InboundMessage> WaitForAsync(Func<InboundMessage, bool> match, string what)
        {
            InboundMessage? found = null;
            await WaitUntilAsync(() => (found = _items.FirstOrDefault(match)) is not null, what);
            return found!;
        }
    }
}

/// <summary>A raw TCP client that reads server lines in the background.</summary>
internal sealed class LineClient : IAsyncDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();
    private readonly Task _reader;
    private volatile bool _closedByPeer;

    private LineClient(TcpClient client)
    {
        _client = client;
        _client.NoDelay = true;
        _stream = client.GetStream();
        _reader = Task.Run(ReadLoopAsync);
    }

    public static async Task<LineClient> ConnectAsync(int port)
    {
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        return new LineClient(client);
    }

    public bool ClosedByPeer => _closedByPeer;

    public Task SendAsync(string text) => SendAsync(Encoding.UTF8.GetBytes(text));

    public async Task SendAsync(byte[] bytes)
    {
        await _stream.WriteAsync(bytes);
        await _stream.FlushAsync();
    }

    /// <summary>Sends a frame terminated with \n.</summary>
    public Task SendLineAsync(string json) => SendAsync(json + "\n");

    public async Task<string> ReadLineAsync(TimeSpan? timeout = null)
    {
        using var cts = new CancellationTokenSource(timeout ?? NetTestSupport.ReplyTimeout);
        try
        {
            return await _lines.Reader.ReadAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            Assert.Fail("No reply line within the timeout");
            throw;
        }
        catch (ChannelClosedException)
        {
            Assert.Fail("Connection closed while waiting for a reply");
            throw;
        }
    }

    /// <summary>Asserts that no line arrives within the silence window.</summary>
    public async Task ExpectSilenceAsync()
    {
        using var cts = new CancellationTokenSource(NetTestSupport.SilenceWindow);
        try
        {
            var line = await _lines.Reader.ReadAsync(cts.Token);
            Assert.Fail("Unexpected reply: " + line);
        }
        catch (OperationCanceledException)
        {
        }
        catch (ChannelClosedException)
        {
        }
    }

    /// <summary>Waits until the server closes the connection.</summary>
    public async Task WaitClosedAsync()
    {
        await _reader.WaitAsync(NetTestSupport.ReplyTimeout);
        Assert.True(_closedByPeer);
    }

    private async Task ReadLoopAsync()
    {
        var buffer = new byte[64 * 1024];
        var pending = new List<byte>();
        try
        {
            while (true)
            {
                var n = await _stream.ReadAsync(buffer);
                if (n == 0) break;
                for (var i = 0; i < n; i++)
                {
                    if (buffer[i] == (byte)'\n')
                    {
                        _lines.Writer.TryWrite(Encoding.UTF8.GetString(pending.ToArray()).TrimEnd('\r'));
                        pending.Clear();
                    }
                    else
                    {
                        pending.Add(buffer[i]);
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
        {
        }
        _closedByPeer = true;
        _lines.Writer.TryComplete();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        try { await _reader.WaitAsync(TimeSpan.FromSeconds(2)); } catch { /* ignore */ }
    }
}
