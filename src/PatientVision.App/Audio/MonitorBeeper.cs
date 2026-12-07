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
/// <para>
/// Click-free lifecycle: the stream starts with a 30 ms master fade-in, every stop / re-open first fades
/// out and plays the fade to the end, and a detected underrun resumes with a fade-in. The thread runs
/// under MMCSS so underruns are rare in the first place.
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
    private const long DrainTimeoutMs = 400;     // end-of-stream fade + buffer play-out, worst case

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
        // Real-time scheduling (MMCSS "Pro Audio", else "Audio"): a starved render thread lets the device
        // buffer run dry, and the resulting dropout of the keep-alive / a tone is heard as a pop.
        var mmcss = Avrt.Join();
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
        finally
        {
            Avrt.Leave(mmcss);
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

            Fill(client, render, renderer, writer, mono, leadFrames, started: false); // pre-roll (fades in)
            if (client.Start() != 0) return;
            _active = true;

            var nextDeviceCheck = Environment.TickCount64 + DeviceCheckMs;
            while (!_stop)
            {
                if (bufferEvent is not null) bufferEvent.WaitOne(EventWaitMs);
                else _stopSignal.WaitOne(PollWaitMs);
                if (_stop) break;

                Fill(client, render, renderer, writer, mono, leadFrames, started: true);

                if (deviceId is not null && Environment.TickCount64 >= nextDeviceCheck)
                {
                    nextDeviceCheck = Environment.TickCount64 + DeviceCheckMs;
                    if (DefaultChanged(enumerator, deviceId)) break; // re-open on the new default endpoint
                }
            }

            // Never cut the stream on a non-zero sample (the keep-alive is always sounding): fade out and let
            // the fade play to the end before stopping. Device loss throws out of here instead (nothing to do).
            FadeOutAndDrain(client, render, renderer, writer, mono, leadFrames, bufferEvent);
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

    /// <summary>Tops the device buffer up to <paramref name="leadFrames"/> of queued audio and returns the
    /// padding (frames still queued) measured before writing. Throws when the device is gone so the caller
    /// re-initialises. A running stream found completely drained has played silence instead of our samples
    /// (thread starved, e.g. CPU load or a GC pause): the synth then resumes with a fade-in, not a step.</summary>
    private static int Fill(IAudioClient client, IAudioRenderClient render, ToneRenderer renderer,
        DeviceSampleWriter writer, float[] mono, int leadFrames, bool started) =>
        Fill(client, render, renderer, writer, mono, leadFrames, started, out _);

    private static int Fill(IAudioClient client, IAudioRenderClient render, ToneRenderer renderer,
        DeviceSampleWriter writer, float[] mono, int leadFrames, bool started, out int written)
    {
        written = 0;
        if (client.GetCurrentPadding(out var padding) != 0) throw new InvalidOperationException("GetCurrentPadding failed");
        if (started && padding == 0) renderer.RecoverFromDropout();
        var frames = leadFrames - (int)padding;
        if (frames <= 0) return (int)padding;
        if (render.GetBuffer((uint)frames, out var data) != 0 || data == IntPtr.Zero)
            throw new InvalidOperationException("GetBuffer failed");

        var playAt = Stopwatch.GetTimestamp() + padding * Stopwatch.Frequency / writer.SampleRate;
        var block = mono.AsSpan(0, frames);
        renderer.Render(block, playAt);
        writer.Write(block, data);
        render.ReleaseBuffer((uint)frames, 0);
        written = frames;
        return (int)padding;
    }

    /// <summary>Fades the output to 0 and keeps feeding silence until every non-silent frame has been
    /// played (bounded by <see cref="DrainTimeoutMs"/>), so the following Stop cuts silence only.</summary>
    private static void FadeOutAndDrain(IAudioClient client, IAudioRenderClient render, ToneRenderer renderer,
        DeviceSampleWriter writer, float[] mono, int leadFrames, AutoResetEvent? bufferEvent)
    {
        renderer.FadeOut();
        long silentQueued = 0;
        var deadline = Environment.TickCount64 + DrainTimeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            var silentBefore = renderer.IsSilent;
            var padding = Fill(client, render, renderer, writer, mono, leadFrames, started: true, out var written);
            if (silentBefore)
            {
                if (padding <= silentQueued) return; // only silence is left in the device buffer
                silentQueued += written;
            }
            if (bufferEvent is not null) bufferEvent.WaitOne(EventWaitMs);
            else Thread.Sleep(PollWaitMs);
        }
    }

    /// <summary>True only when a different default endpoint exists. A failed or transient lookup keeps the
    /// current stream: re-opening it would restart the output for nothing.</summary>
    private static bool DefaultChanged(IMMDeviceEnumerator enumerator, string deviceId)
    {
        object? current = null;
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(Wasapi.ERender, Wasapi.EConsole, out current) != 0 || current is null) return false;
            var id = DeviceId((IMMDevice)current);
            return id is not null && id != deviceId;
        }
        catch (Exception)
        {
            return false;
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
