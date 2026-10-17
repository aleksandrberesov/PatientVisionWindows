using System.Buffers;
using System.Globalization;
using System.IO.Pipelines;
using System.Net.Sockets;

namespace PatientVision.Core.Network;

// Relay mode: client ⇄ PatientVision ⇄ upstream, forwarded byte-for-byte. Both directions are teed into pipes so
// the client's lines are decoded by the normal frame handler (as a passive tap: cache, catalogue, MessageReceived,
// traffic log, never a reply) and the upstream's replies are logged. A slow or failed tap never holds up forwarding.
internal sealed partial class MonitorSession
{
    /// <summary>After the client stops sending, how long upstream replies are still passed back.</summary>
    private static readonly TimeSpan RelayDrain = TimeSpan.FromSeconds(5);

    private static readonly PipeOptions TapPipeOptions = new(pauseWriterThreshold: 0);

    private Socket? _upstream;

    private async Task RunRelayAsync(CancellationToken ct)
    {
        var options = _server.Options;
        var target = string.Create(CultureInfo.InvariantCulture, $"{options.UpstreamHost}:{options.UpstreamPort}");
        var upstream = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        _upstream = upstream;
        try
        {
            using var connect = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connect.CancelAfter(options.UpstreamConnectTimeout);
            await upstream.ConnectAsync(options.UpstreamHost!, options.UpstreamPort, connect.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException or ObjectDisposedException)
        {
            _server.TrafficLog.RecordEvent(TcpTrafficEvent.ConnectFailed, $"{Tag} {Peer}: upstream {target} unreachable: {e.Message}", isError: true);
            return;
        }
        _server.TrafficLog.RecordEvent(TcpTrafficEvent.Connected, $"{Tag} {Peer} relayed to upstream {target}");

        var upstreamStream = new NetworkStream(upstream, ownsSocket: false);
        var requestTap = new Pipe(TapPipeOptions);
        var replyTap = new Pipe(TapPipeOptions);
        var tapping = Task.WhenAll(
            LineFramer.RunAsync(requestTap.Reader, this, options.MaxLineBytes, ct),
            LineFramer.RunAsync(replyTap.Reader, new ReplyTap(this), options.MaxLineBytes, ct));
        var up = PumpAsync(_stream, upstreamStream, requestTap.Writer, ct);
        var down = PumpAsync(upstreamStream, _stream, replyTap.Writer, ct);

        if (await Task.WhenAny(up, down).ConfigureAwait(false) == up)
        {
            // The client finished sending: pass the half-close on and let the last replies through.
            try { upstream.Shutdown(SocketShutdown.Send); } catch { /* upstream already gone */ }
            await Task.WhenAny(down, Task.Delay(RelayDrain, CancellationToken.None)).ConfigureAwait(false);
        }
        Close();
        try
        {
            await Task.WhenAll(up, down, tapping).ConfigureAwait(false);
        }
        catch
        {
            // A tap failure must not surface: forwarding is what matters, and it has ended anyway.
        }
    }

    private void CloseRelay()
    {
        if (_upstream is not { } upstream) return;
        try { upstream.Shutdown(SocketShutdown.Both); } catch { /* already gone */ }
        upstream.Dispose();
    }

    private static async Task PumpAsync(Stream from, Stream to, PipeWriter tee, CancellationToken ct)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        var teeing = true;
        try
        {
            while (true)
            {
                var n = await from.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
                if (n == 0) break;
                await to.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                if (!teeing) continue;
                var flush = await tee.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                teeing = !flush.IsCompleted; // the tap gave up (e.g. an over-long line): keep forwarding regardless
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // Either side closed; the caller tears the relay down.
        }
        finally
        {
            await tee.CompleteAsync().ConfigureAwait(false);
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Logs the upstream's reply lines; nothing else.</summary>
    private sealed class ReplyTap(MonitorSession session) : IFrameSink
    {
        public ValueTask<FrameAction> OnLineAsync(ReadOnlySequence<byte> line, long wireBytes)
        {
            session._server.TrafficLog.RecordRelayedReply(session.Tag, line, wireBytes);
            return ValueTask.FromResult(FrameAction.Continue);
        }

        public void OnUploadData(ReadOnlySequence<byte> chunk)
        {
        }

        public ValueTask<bool> OnUploadCompleteAsync() => ValueTask.FromResult(true);

        public void OnOverflow(long bufferedBytes)
        {
        }
    }
}
