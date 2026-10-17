using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace PatientVision.Core.Network;

/// <summary>
/// PatientVision's monitor server (docs/protocol/tcp-protocol.md): listens on several ports, accepts any number of
/// concurrent clients, detects each session's dialect (CardioSimulator ECG, NeoCryBaby patient state, PatientVision
/// extensions) and answers with that dialect's reply rules. Optionally relays one port to an upstream server.
/// <para>
/// Threading: <see cref="MessageReceived"/> and <see cref="StatusChanged"/> are raised on background (thread-pool)
/// threads — a session's frames in wire order, after that frame's reply was written. Handlers must be short and
/// non-blocking and must marshal to the UI thread before touching <c>MonitorState</c> (enqueue, never wait).
/// A throwing handler is isolated. <see cref="StatusProvider"/> is also called on those threads.
/// </para>
/// </summary>
public sealed class MonitorTcpServer : IAsyncDisposable, IDisposable
{
    private readonly object _gate = new();
    private readonly object _publishGate = new();
    private readonly ConcurrentDictionary<int, MonitorSession> _sessions = new();
    private readonly List<TcpListener> _listeners = new();
    private readonly List<Task> _tasks = new();
    private IReadOnlyList<PortStatus> _ports = Array.Empty<PortStatus>();
    private CancellationTokenSource? _cts;
    private int _nextSessionId;

    public MonitorTcpServer(MonitorServerOptions? options = null, TcpTrafficLog? trafficLog = null, RhythmCache? cache = null)
    {
        Options = options ?? new MonitorServerOptions();
        TrafficLog = trafficLog ?? new TcpTrafficLog();
        Cache = cache ?? new RhythmCache();
    }

    public MonitorServerOptions Options { get; }

    /// <summary>Every frame, reply and connection event (the "Server message log" window reads it).</summary>
    public TcpTrafficLog TrafficLog { get; }

    /// <summary>Recorded rhythms and the uploaded catalogue, shared by all sessions.</summary>
    public RhythmCache Cache { get; }

    /// <summary>Supplies <c>monitor_status</c> / <c>battery</c> replies; called on network threads, must be thread-safe
    /// (e.g. <c>() =&gt; publisher.Current</c>, see <see cref="MonitorStatusPublisher"/>).</summary>
    public Func<MonitorStatusSnapshot>? StatusProvider { get; set; }

    /// <summary>A client frame was decoded (background thread, see the class remarks).</summary>
    public event Action<InboundMessage>? MessageReceived;

    /// <summary>Ports, sessions or a session's dialect changed (background thread, serialized, in order).</summary>
    public event Action<MonitorServerStatus>? StatusChanged;

    public bool IsRunning
    {
        get { lock (_gate) return _cts is not null; }
    }

    internal int SessionCount => _sessions.Count;

    /// <summary>Current snapshot of ports and sessions.</summary>
    public MonitorServerStatus Status
    {
        get
        {
            lock (_gate)
            {
                if (_cts is null) return MonitorServerStatus.Stopped;
                var sessions = _sessions.Values.OrderBy(s => s.Id).Select(s => s.Info).ToArray();
                return new MonitorServerStatus(true, _ports, sessions);
            }
        }
    }

    /// <summary>
    /// Opens every configured port. A port that cannot be bound is reported in the returned status (and the traffic
    /// log), never thrown. Idempotent while running.
    /// </summary>
    public MonitorServerStatus Start()
    {
        lock (_gate)
        {
            if (_cts is not null) return Status;
            _cts = new CancellationTokenSource();
            var relayPort = Options.RelayEnabled ? Options.RelayPort : null;
            var ports = new List<PortStatus>();
            foreach (var port in Options.Ports.Distinct())
            {
                if (port != 0 && port == relayPort) continue; // the relay takes this port over
                ports.Add(Listen(port, relay: false, _cts.Token));
            }
            if (relayPort is { } relay) ports.Add(Listen(relay, relay: true, _cts.Token));
            _ports = ports;
        }
        NotifyStatusChanged();
        return Status;
    }

    /// <summary>Closes every port and session and waits (bounded) for their tasks.</summary>
    public async Task StopAsync()
    {
        CancellationTokenSource? cts;
        TcpListener[] listeners;
        lock (_gate)
        {
            cts = _cts;
            if (cts is null) return;
            _cts = null;
            listeners = _listeners.ToArray();
            _listeners.Clear();
            _ports = Array.Empty<PortStatus>();
        }

        cts.Cancel();
        foreach (var listener in listeners)
        {
            try { listener.Stop(); } catch (SocketException) { /* closing anyway */ }
        }
        foreach (var session in _sessions.Values) session.Close();

        Task[] tasks;
        lock (_gate)
        {
            tasks = _tasks.ToArray();
            _tasks.Clear();
        }
        try
        {
            await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch
        {
            // Sessions report their own failures; shutdown proceeds regardless.
        }
        cts.Dispose();
        TrafficLog.RecordEvent(TcpTrafficEvent.Disconnected, "server stopped");
        NotifyStatusChanged();
    }

    /// <summary>
    /// Pushes a <c>monitor_event</c> to every session that said <c>hello</c> with the <c>events</c> capability (never to
    /// ECG or relayed sessions). Fire-and-forget; returns the number of sessions it was queued for.
    /// </summary>
    public int Broadcast(TcpMessage.MonitorEventMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var count = 0;
        foreach (var session in _sessions.Values)
        {
            if (!session.WantsEvents) continue;
            count++;
            _ = session.SendAsync(message).AsTask();
        }
        return count;
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    public void Dispose() => StopAsync().GetAwaiter().GetResult();

    // ---- used by MonitorSession ------------------------------------------------------------------------------

    internal MonitorStatusSnapshot CurrentStatus()
    {
        try
        {
            return StatusProvider?.Invoke() ?? MonitorStatusSnapshot.Default;
        }
        catch
        {
            return MonitorStatusSnapshot.Default;
        }
    }

    internal TcpMessage.WelcomeMessage CreateWelcome(string? id, int sessionId)
    {
        var capabilities = new List<string> { "ecg", "vitals", "parameters", "alarms", "nibp", "settings", "status", "events" };
        if (Options.RelayEnabled) capabilities.Add("relay");
        IReadOnlyList<PortStatus> ports;
        lock (_gate) ports = _ports;
        return new TcpMessage.WelcomeMessage
        {
            Id = id,
            Protocol = TcpProtocol.ProtocolVersion,
            App = Options.AppName,
            Version = Options.AppVersion,
            Capabilities = capabilities,
            Ports = ports.Where(p => p.Listening).Select(p => p.Port).ToArray(),
            Session = sessionId,
        };
    }

    internal void PublishMessage(InboundMessage message)
    {
        var handlers = MessageReceived;
        if (handlers is null) return;
        foreach (var d in handlers.GetInvocationList())
        {
            try { ((Action<InboundMessage>)d)(message); }
            catch { /* a broken subscriber must never break the session */ }
        }
    }

    internal void NotifyStatusChanged()
    {
        lock (_publishGate)
        {
            var handlers = StatusChanged;
            if (handlers is null) return;
            var status = Status;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action<MonitorServerStatus>)d)(status); }
                catch { /* isolated, see the class remarks */ }
            }
        }
    }

    // ---- listening -------------------------------------------------------------------------------------------

    private PortStatus Listen(int port, bool relay, CancellationToken ct)
    {
        var listener = new TcpListener(Options.BindAddress, port);
        try
        {
            listener.Start(backlog: 16);
        }
        catch (SocketException e)
        {
            TrafficLog.RecordEvent(TcpTrafficEvent.Listening,
                string.Create(CultureInfo.InvariantCulture, $"cannot listen on {Options.BindAddress}:{port}: {e.Message}"), isError: true);
            return new PortStatus(port, false, relay, e.Message);
        }

        var actual = ((IPEndPoint)listener.LocalEndpoint).Port;
        _listeners.Add(listener);
        TrafficLog.RecordEvent(TcpTrafficEvent.Listening, relay
            ? string.Create(CultureInfo.InvariantCulture, $"relay {Options.BindAddress}:{actual} -> {Options.UpstreamHost}:{Options.UpstreamPort}")
            : string.Create(CultureInfo.InvariantCulture, $"listening on {Options.BindAddress}:{actual}"));
        _tasks.Add(Task.Run(() => AcceptLoopAsync(listener, actual, relay, ct)));
        return new PortStatus(actual, true, relay, null);
    }

    private async Task AcceptLoopAsync(TcpListener listener, int port, bool relay, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            Socket socket;
            try
            {
                socket = await listener.AcceptSocketAsync(ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException || ct.IsCancellationRequested)
            {
                return;
            }
            catch (SocketException)
            {
                continue; // e.g. a client reset before the accept completed
            }

            MonitorSession session;
            try
            {
                socket.NoDelay = true;
                session = new MonitorSession(this, socket, Interlocked.Increment(ref _nextSessionId), port, relay, ct);
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or IOException or InvalidOperationException)
            {
                // The peer vanished between accept and setup; drop it and keep accepting.
                try { socket.Dispose(); } catch { /* already gone */ }
                TrafficLog.RecordEvent(TcpTrafficEvent.ConnectFailed, $"port {port}: {e.Message}", isError: true);
                continue;
            }
            _sessions[session.Id] = session;
            TrafficLog.RecordEvent(TcpTrafficEvent.Connected,
                string.Create(CultureInfo.InvariantCulture, $"{session.Tag} {session.Peer} connected on port {port}"));
            NotifyStatusChanged();

            var task = Task.Run(() => RunSessionAsync(session));
            lock (_gate)
            {
                _tasks.RemoveAll(t => t.IsCompleted);
                _tasks.Add(task);
            }
        }
    }

    private async Task RunSessionAsync(MonitorSession session)
    {
        var reason = "closed by peer";
        try
        {
            await session.RunAsync().ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            reason = e.Message;
        }
        catch (Exception e)
        {
            // A bug in frame handling must cost one connection, never the process.
            reason = "session failed: " + e.Message;
        }
        finally
        {
            session.Dispose();
            _sessions.TryRemove(session.Id, out _);
            TrafficLog.RecordEvent(TcpTrafficEvent.Disconnected, $"{session.Tag} {session.Peer} disconnected ({reason})");
            NotifyStatusChanged();
        }
    }
}
