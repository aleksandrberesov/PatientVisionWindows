using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PatientVision.App.Audio;

/// <summary>
/// Low-latency output for the monitor tones: ONE continuous WASAPI shared-mode render stream on the
/// default endpoint, kept open for the app's lifetime (ported from NeoCryBaby/CardioSimulator).
/// <para>
/// Why a permanent stream and not one-shot sounds: on Bluetooth (A2DP) and power-saving endpoints the
/// link suspends between sounds and swallows short beeps; a continuously running stream carrying the
/// optional sub-audible keep-alive (see <see cref="ToneSynth.KeepAliveLevel"/>) keeps it awake, and
/// every tone is synthesised straight into that stream at sample accuracy.
/// </para>
/// <para>
/// A background MTA thread owns the stream. It runs event-driven (woken every device period, ~10 ms)
/// with a 50 ms fill lead, falling back to the original 8 ms polling of a full 100 ms buffer if the
/// driver refuses event mode. If no device exists, or the device fails, it retries every second; it
/// also re-opens on the new default endpoint within ~2 s when the user switches output (e.g. a
/// Bluetooth speaker connects). Callers never see any of this: with no device the engine is silent.
/// </para>
/// </summary>
internal sealed class MonitorBeeper : IDisposable
{
    private const long BufferHns = 1_000_000;   // 100 ms device buffer capacity
    private const double EventLeadSec = 0.050;  // fill target in event mode
    private const double EventWakeSec = 0.012;  // one device period + slack
    private const double PollWakeSec = 0.020;   // Sleep(8) granularity is ~15.6 ms
    private const int EventWaitMs = 20;
    private const int PollWaitMs = 8;
    private const int RetryDelayMs = 1000;
    private const long DeviceCheckMs = 2000;

    private readonly ToneControl _control;
    private readonly ManualResetEvent _stopSignal = new(false);
    private readonly Thread? _thread;
    private volatile bool _stop;
    private volatile bool _active;
    private bool _eventMode = true;
    private int _disposed;

    public MonitorBeeper(ToneControl control)
    {
        _control = control;
        try
        {
            _thread = new Thread(RenderLoop) { IsBackground = true, Name = "MonitorAudio", Priority = ThreadPriority.AboveNormal };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }
        catch (Exception)
        {
            _thread = null; // no audio thread: stay a silent no-op
        }
    }

    /// <summary>True while a device stream is running.</summary>
    public bool IsActive => _active;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop = true;
        _stopSignal.Set();
        if (_thread is null || _thread.Join(1000)) _stopSignal.Dispose();
    }

    private void RenderLoop()
    {
        try
        {
            while (!_stop)
            {
                try { RenderOnce(); }
                catch (Exception) { /* device lost or init failed: retry below */ }
                _active = false;
                if (_stop) break;
                _stopSignal.WaitOne(RetryDelayMs);
            }
        }
        catch (Exception)
        {
            // Never let the audio thread take the process down.
        }
    }

    private void RenderOnce()
    {
        object? enumeratorObj = null, deviceObj = null, clientObj = null, renderObj = null;
        var format = IntPtr.Zero;
        AutoResetEvent? bufferEvent = null;
        try
        {
            enumeratorObj = Activator.CreateInstance(Type.GetTypeFromCLSID(Wasapi.ClsidMMDeviceEnumerator, throwOnError: true)!);
            var enumerator = (IMMDeviceEnumerator)enumeratorObj!;
            if (enumerator.GetDefaultAudioEndpoint(Wasapi.ERender, Wasapi.EConsole, out deviceObj) != 0 || deviceObj is null) return;
            var device = (IMMDevice)deviceObj;
            var deviceId = DeviceId(device);

            var iidClient = Wasapi.IidAudioClient;
            if (device.Activate(ref iidClient, Wasapi.ClsctxAll, IntPtr.Zero, out clientObj) != 0 || clientObj is null) return;
            var client = (IAudioClient)clientObj;
            if (client.GetMixFormat(out format) != 0 || format == IntPtr.Zero) return;

            var eventMode = _eventMode;
            var flags = eventMode ? Wasapi.StreamFlagsEventCallback : 0u;
            if (client.Initialize(Wasapi.ShareModeShared, flags, BufferHns, 0, format, IntPtr.Zero) != 0)
            {
                _eventMode = false; // next attempt: plain polling, as in the original engine
                return;
            }
            if (eventMode)
            {
                bufferEvent = new AutoResetEvent(false);
                if (client.SetEventHandle(bufferEvent.SafeWaitHandle.DangerousGetHandle()) != 0)
                {
                    _eventMode = false;
                    return;
                }
            }
            if (client.GetBufferSize(out var bufferFrames) != 0 || bufferFrames == 0) return;
            var writer = DeviceSampleWriter.Create(format, (int)bufferFrames);
            if (writer is null) return;

            var iidRender = Wasapi.IidAudioRenderClient;
            if (client.GetService(ref iidRender, out renderObj) != 0 || renderObj is null) return;
            var render = (IAudioRenderClient)renderObj;

            var sampleRate = writer.SampleRate;
            var leadFrames = eventMode ? Math.Min((int)bufferFrames, (int)(EventLeadSec * sampleRate)) : (int)bufferFrames;
            var latencySec = (double)leadFrames / sampleRate + (eventMode ? EventWakeSec : PollWakeSec);
            var renderer = new ToneRenderer(_control, sampleRate, latencySec);
            var mono = new float[bufferFrames];

            Fill(client, render, renderer, writer, mono, leadFrames); // pre-roll before Start
            if (client.Start() != 0) return;
            _active = true;

            var nextDeviceCheck = Environment.TickCount64 + DeviceCheckMs;
            while (!_stop)
            {
                if (bufferEvent is not null) bufferEvent.WaitOne(EventWaitMs);
                else _stopSignal.WaitOne(PollWaitMs);
                if (_stop) break;

                Fill(client, render, renderer, writer, mono, leadFrames);

                if (deviceId is not null && Environment.TickCount64 >= nextDeviceCheck)
                {
                    nextDeviceCheck = Environment.TickCount64 + DeviceCheckMs;
                    if (!IsDefault(enumerator, deviceId)) break; // re-open on the new default endpoint
                }
            }

            try { client.Stop(); } catch (Exception) { }
        }
        finally
        {
            if (format != IntPtr.Zero) Marshal.FreeCoTaskMem(format);
            if (renderObj is not null) Marshal.ReleaseComObject(renderObj);
            if (clientObj is not null) Marshal.ReleaseComObject(clientObj);
            if (deviceObj is not null) Marshal.ReleaseComObject(deviceObj);
            if (enumeratorObj is not null) Marshal.ReleaseComObject(enumeratorObj);
            bufferEvent?.Dispose();
        }
    }

    /// <summary>Tops the device buffer up to <paramref name="leadFrames"/> of queued audio. Throws when
    /// the device is gone so the caller re-initialises.</summary>
    private static void Fill(IAudioClient client, IAudioRenderClient render, ToneRenderer renderer,
        DeviceSampleWriter writer, float[] mono, int leadFrames)
    {
        if (client.GetCurrentPadding(out var padding) != 0) throw new InvalidOperationException("GetCurrentPadding failed");
        var frames = leadFrames - (int)padding;
        if (frames <= 0) return;
        if (render.GetBuffer((uint)frames, out var data) != 0 || data == IntPtr.Zero)
            throw new InvalidOperationException("GetBuffer failed");

        var playAt = Stopwatch.GetTimestamp() + padding * Stopwatch.Frequency / writer.SampleRate;
        var block = mono.AsSpan(0, frames);
        renderer.Render(block, playAt);
        writer.Write(block, data);
        render.ReleaseBuffer((uint)frames, 0);
    }

    private static bool IsDefault(IMMDeviceEnumerator enumerator, string deviceId)
    {
        object? current = null;
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(Wasapi.ERender, Wasapi.EConsole, out current) != 0 || current is null) return false;
            return DeviceId((IMMDevice)current) == deviceId;
        }
        finally
        {
            if (current is not null) Marshal.ReleaseComObject(current);
        }
    }

    private static string? DeviceId(IMMDevice device)
    {
        if (device.GetId(out var id) != 0 || id == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUni(id); }
        finally { Marshal.FreeCoTaskMem(id); }
    }
}
