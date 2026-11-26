using System.Buffers;
using System.Globalization;
using System.IO.Pipelines;
using System.Net.Sockets;

namespace PatientVision.Core.Network;

/// <summary>
/// One client connection: framing (<see cref="LineFramer"/>), per-session dialect detection and the reply table of
/// docs/protocol/tcp-protocol.md §4, one write lock so frames never interleave and the log order equals the wire
/// order. A relayed session (MonitorSession.Relay.cs) runs the same frame handling as a passive tap and never
/// writes anything of its own.
/// </summary>
internal sealed partial class MonitorSession : IFrameSink, IDisposable
{
    private const int UploadPreviewBytes = 8 * 1024;
    private const int MaxManifestBytes = 32 * 1024 * 1024;

    private static readonly HashSet<string> AckedCommands = new(StringComparer.Ordinal)
    {
        TcpMessage.MonitorConfigMessage.TypeName,
        TcpMessage.CprMessage.TypeName, TcpMessage.EventMessage.TypeName, TcpMessage.PatientInfoMessage.TypeName,
        TcpMessage.ParametersMessage.TypeName, TcpMessage.AlarmLimitsMessage.TypeName, TcpMessage.AlarmMessage.TypeName,
        TcpMessage.NibpMessage.TypeName, TcpMessage.MonitorSettingsMessage.TypeName,
    };

    private readonly MonitorTcpServer _server;
    private readonly Socket _socket;
    private readonly NetworkStream _stream;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _cts;
    private int _dialect;
    private volatile bool _wantsEvents;
    private volatile string? _clientApp;
    private string? _uid;
    private TcpMessage.QueryCommand? _pendingQuery;
    private PendingUpload? _upload;
    private int _closed;

    public MonitorSession(MonitorTcpServer server, Socket socket, int id, int localPort, bool relayed, CancellationToken serverToken)
    {
        _server = server;
        _socket = socket;
        _stream = new NetworkStream(socket, ownsSocket: true);
        _cts = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
        Id = id;
        LocalPort = localPort;
        Relayed = relayed;
        Peer = socket.RemoteEndPoint?.ToString() ?? "?";
        Tag = relayed
            ? string.Create(CultureInfo.InvariantCulture, $"#{id} relay")
            : string.Create(CultureInfo.InvariantCulture, $"#{id}");
    }

    public int Id { get; }
    public int LocalPort { get; }
    public bool Relayed { get; }
    public string Peer { get; }
    public DateTimeOffset ConnectedAt { get; } = DateTimeOffset.Now;

    /// <summary>Summary prefix in the traffic log.</summary>
    public string Tag { get; }

    public TcpDialect Dialect => (TcpDialect)Volatile.Read(ref _dialect);

    /// <summary>Eligible for <see cref="MonitorTcpServer.Broadcast"/>: said hello with "events", not ECG, not relayed.</summary>
    public bool WantsEvents => _wantsEvents && !Relayed && Dialect != TcpDialect.Ecg;

    public SessionInfo Info => new(Id, Peer, LocalPort, Dialect, Relayed, ConnectedAt, _clientApp);

    public Task RunAsync() => Relayed ? RunRelayAsync(_cts.Token) : RunDirectAsync(_cts.Token);

    /// <summary>Closes the connection (idempotent); the read loop then ends and the server forgets the session.</summary>
    public void Close()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        try { _socket.Shutdown(SocketShutdown.Both); } catch { /* already gone */ }
        try { _stream.Dispose(); } catch { /* already gone */ }
        CloseRelay();
    }

    /// <summary>Called once the session task has finished.</summary>
    public void Dispose()
    {
        Close();
        _cts.Dispose();
    }

    private async Task RunDirectAsync(CancellationToken ct)
    {
        var reader = PipeReader.Create(_stream, new StreamPipeReaderOptions(bufferSize: 64 * 1024, minimumReadSize: 16 * 1024, leaveOpen: true));
        await LineFramer.RunAsync(reader, this, _server.Options.MaxLineBytes, ct).ConfigureAwait(false);
    }

    // ---- IFrameSink ------------------------------------------------------------------------------------------

    public async ValueTask<FrameAction> OnLineAsync(ReadOnlySequence<byte> line, long wireBytes)
    {
        TcpMessage message;
        try
        {
            message = TcpProtocol.Decode(line);
        }
        catch (TcpProtocolException e)
        {
            _server.TrafficLog.RecordInvalidFrame(Tag, line, wireBytes, e.Message, e.MessageId);
            // Only a PatientVision-dialect client is told about a broken frame; the existing apps never expect it.
            if (!Relayed && Dialect == TcpDialect.PatientVision && e.MessageId is not null && !e.IsUnknownType)
            {
                await SendAsync(new TcpMessage.AckMessage { Id = e.MessageId, Uid = _uid, Ok = false, Status = "error", Message = e.Message })
                    .ConfigureAwait(false);
            }
            return FrameAction.Continue;
        }

        _server.TrafficLog.RecordIncomingFrame(Tag, message, line, wireBytes);
        _uid ??= message.Uid;
        var before = Dialect;
        var after = DialectDetector.Update(before, message);
        if (after != before)
        {
            Volatile.Write(ref _dialect, (int)after);
            _server.NotifyStatusChanged();
        }

        var action = Relayed ? Observe(message) : await RespondAsync(message).ConfigureAwait(false);
        if (message is not TcpMessage.UploadMessage) Publish(message);
        return action;
    }

    public void OnUploadData(ReadOnlySequence<byte> chunk)
    {
        if (_upload is not { } u) return;
        foreach (var segment in chunk)
        {
            var span = segment.Span;
            if (u.PreviewLength < UploadPreviewBytes)
            {
                var n = Math.Min(span.Length, UploadPreviewBytes - u.PreviewLength);
                span[..n].CopyTo(u.Preview.AsSpan(u.PreviewLength));
                u.PreviewLength += n;
            }
            u.Content?.Write(span);
        }
    }

    public async ValueTask<bool> OnUploadCompleteAsync()
    {
        if (_upload is not { } u) return true;
        _upload = null;
        _server.TrafficLog.RecordIncomingPayload(Tag, u.Header.Filename, u.Preview.AsSpan(0, u.PreviewLength), u.Header.Size);
        if (u.Content is { } content)
        {
            var text = System.Text.Encoding.UTF8.GetString(content.GetBuffer(), 0, (int)content.Length);
            _server.Cache.SetCatalog(RhythmCatalog.Parse(text));
        }
        // Echo the upload's id (never a verdict, never a bare ack): CardioSimulator matches it to no waiter.
        if (!Relayed && u.Header.Id is not null)
        {
            await SendAsync(new TcpMessage.AckMessage { Id = u.Header.Id, Filename = u.Header.Filename, Bytes = u.Header.Size })
                .ConfigureAwait(false);
        }
        Publish(u.Header);
        return true;
    }

    public void OnOverflow(long bufferedBytes)
    {
        var outcome = Relayed ? "tap stopped, forwarding continues" : "connection dropped";
        _server.TrafficLog.RecordEvent(TcpTrafficEvent.ReceiveOverflow,
            string.Create(CultureInfo.InvariantCulture,
                $"{Tag} {Peer}: {bufferedBytes} bytes without a newline (limit {_server.Options.MaxLineBytes}); {outcome}"),
            isError: true);
    }

    // ---- Reply table -----------------------------------------------------------------------------------------

    private async ValueTask<FrameAction> RespondAsync(TcpMessage message)
    {
        switch (message)
        {
            case TcpMessage.TimeMessage or TcpMessage.PointsMessage or TcpMessage.AckMessage:
                break; // never answered
            case TcpMessage.QueryCommand query:
                var cached = _server.Cache.Contains(query.Pathology, query.Hash);
                _pendingQuery = cached ? null : query;
                await SendVerdictAsync(query.Id, cached ? TcpProtocol.StatusOk : TcpProtocol.StatusNoData).ConfigureAwait(false);
                break;
            case TcpMessage.RhythmMessage rhythm:
                StoreRhythm(rhythm);
                await SendVerdictAsync(rhythm.Id, TcpProtocol.StatusOk).ConfigureAwait(false);
                break;
            case TcpMessage.StartCommand start:
                if (Dialect == TcpDialect.Ecg || start.IsEcgStart) await SendVerdictAsync(start.Id, TcpProtocol.StatusOk).ConfigureAwait(false);
                else if (start.Id is not null) await SendAckAsync(start.Id, "started").ConfigureAwait(false);
                break;
            case TcpMessage.StopCommand stop:
                if (Dialect != TcpDialect.Ecg && stop.Id is not null) await SendAckAsync(stop.Id, "stopped").ConfigureAwait(false);
                break;
            case TcpMessage.UploadMessage upload:
                return BeginUpload(upload);
            case TcpMessage.BatteryRequestCommand battery:
                await SendAsync(new TcpMessage.BatteryMessage { Id = battery.Id, Uid = _uid, Percent = _server.CurrentStatus().BatteryPercent })
                    .ConfigureAwait(false);
                break;
            case TcpMessage.SensorsRequestCommand sensors:
                await SendAsync(new TcpMessage.SensorsMessage { Id = sensors.Id, Uid = _uid }).ConfigureAwait(false);
                break;
            case TcpMessage.ActionsRequestCommand actions:
                // A monitor grades nothing: the list is always empty (the robot's is too today).
                await SendAsync(new TcpMessage.ActionsMessage { Id = actions.Id, Uid = _uid }).ConfigureAwait(false);
                break;
            case TcpMessage.HelloMessage hello:
                _wantsEvents = hello.HasCapability(TcpMessage.HelloMessage.EventsCapability);
                _clientApp = hello.App;
                await SendAsync(_server.CreateWelcome(hello.Id, Id)).ConfigureAwait(false);
                _server.NotifyStatusChanged();
                break;
            case TcpMessage.PingMessage ping:
                await SendAsync(new TcpMessage.PongMessage
                {
                    Id = ping.Id,
                    Uid = _uid,
                    Datetime = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffK", CultureInfo.InvariantCulture),
                }).ConfigureAwait(false);
                break;
            case TcpMessage.MonitorStatusRequest request:
                await SendAsync(_server.CurrentStatus().ToMessage(request.Id, _server.SessionCount) with { Uid = _uid }).ConfigureAwait(false);
                break;
            default:
                // Commands are acknowledged only when they carry an id, and never on an ECG session (any extra
                // frame there could be read as a cache verdict by CardioSimulator).
                if (message.Id is not null && Dialect != TcpDialect.Ecg && AckedCommands.Contains(message.Type))
                {
                    await SendAckAsync(message.Id, "ok").ConfigureAwait(false);
                }
                break;
        }
        return FrameAction.Continue;
    }

    /// <summary>Relay tap: keep the cache and catalogue in step with what the upstream server receives, reply nothing.</summary>
    private FrameAction Observe(TcpMessage message)
    {
        switch (message)
        {
            case TcpMessage.QueryCommand query:
                _pendingQuery = query;
                break;
            case TcpMessage.RhythmMessage rhythm:
                StoreRhythm(rhythm);
                break;
            case TcpMessage.UploadMessage upload:
                return BeginUpload(upload);
            case TcpMessage.HelloMessage hello:
                _clientApp = hello.App;
                _server.NotifyStatusChanged();
                break;
        }
        return FrameAction.Continue;
    }

    private void StoreRhythm(TcpMessage.RhythmMessage rhythm)
    {
        // TemplateTCPServer's pendingQuery: the rhythm answers the last no_data query for the same pathology.
        var queriedHash = _pendingQuery is { } q && q.Pathology == rhythm.Pathology ? q.Hash : null;
        _pendingQuery = null;
        _server.Cache.Store(rhythm, queriedHash);
    }

    private FrameAction BeginUpload(TcpMessage.UploadMessage upload)
    {
        if (upload.Size > _server.Options.MaxUploadBytes)
        {
            _server.TrafficLog.RecordEvent(TcpTrafficEvent.ReceiveOverflow,
                string.Create(CultureInfo.InvariantCulture,
                    $"{Tag} upload {upload.Filename}: {upload.Size} bytes exceeds the {_server.Options.MaxUploadBytes}-byte limit"),
                isError: true);
            // A relayed upload still has to be skipped so the tap stays in frame; a direct one ends the session.
            if (!Relayed) return FrameAction.CloseSession;
            _upload = new PendingUpload(upload, null);
            return FrameAction.Upload(upload.Size);
        }
        var isManifest = upload.Filename.EndsWith("manifest.txt", StringComparison.OrdinalIgnoreCase) && upload.Size <= MaxManifestBytes;
        _upload = new PendingUpload(upload, isManifest ? new MemoryStream((int)upload.Size) : null);
        return FrameAction.Upload(upload.Size);
    }

    private void Publish(TcpMessage message) =>
        _server.PublishMessage(new InboundMessage(Id, Dialect, message, Peer) { LocalPort = LocalPort, Relayed = Relayed });

    // ---- Writing ---------------------------------------------------------------------------------------------

    private ValueTask<bool> SendVerdictAsync(string? id, string status) =>
        WriteLineAsync(TcpProtocol.EncodeVerdict(id, status), null);

    private ValueTask<bool> SendAckAsync(string id, string status) =>
        SendAsync(new TcpMessage.AckMessage { Id = id, Uid = _uid, Ok = true, Status = status });

    /// <summary>Writes one frame. Never throws; false when the session is gone (it is then closed).</summary>
    public ValueTask<bool> SendAsync(TcpMessage message) => WriteLineAsync(TcpProtocol.Encode(message), message);

    private async ValueTask<bool> WriteLineAsync(string json, TcpMessage? message)
    {
        if (Relayed || Volatile.Read(ref _closed) != 0) return false;
        var bytes = System.Text.Encoding.UTF8.GetBytes(json + "\n");
        try
        {
            await _writeLock.WaitAsync(_cts.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
        {
            return false;
        }
        try
        {
            // Recorded inside the lock so the log order equals the wire order.
            _server.TrafficLog.RecordOutgoingLine(Tag, json, message);
            using var timeout = new CancellationTokenSource(_server.Options.WriteTimeout);
            await _stream.WriteAsync(bytes, timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            _server.TrafficLog.RecordEvent(TcpTrafficEvent.SendFailed, $"{Tag} {Peer}: {e.Message}", isError: true);
            Close();
            return false;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private sealed class PendingUpload(TcpMessage.UploadMessage header, MemoryStream? content)
    {
        public TcpMessage.UploadMessage Header { get; } = header;
        public MemoryStream? Content { get; } = content;
        public byte[] Preview { get; } = new byte[(int)Math.Min(UploadPreviewBytes, Math.Max(1, header.Size))];
        public int PreviewLength { get; set; }
    }
}
