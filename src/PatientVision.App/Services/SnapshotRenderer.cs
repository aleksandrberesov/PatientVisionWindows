using System.Numerics;
using Microsoft.Graphics.Canvas;
using PatientVision.App.Rendering;
using PatientVision.Core.Localization;

namespace PatientVision.App.Services;

/// <summary>
/// Offscreen render of the monitor at design size, used to compare against the concept image
/// (tools\compare_concept.py) and as golden images for the Android port (tools\goldens.ps1).
/// Deterministic: a fixed clock, a fixed number of simulated 1/60 s frames and a named scenario.
/// </summary>
public static class SnapshotRenderer
{
    /// <summary>Scenario names accepted by --snapshot-scenario (default "default").</summary>
    public static readonly IReadOnlyList<string> Scenarios = new[]
    {
        "default", "vtach", "hypoxia", "leads_off", "nbp_measuring", "audio_paused",
        "privacy", "standby", "frozen", "ru",
    };

    public static int Run(LaunchOptions options)
    {
        try
        {
            using var host = new MonitorHost(interactive: false);
            var scenario = (options.SnapshotScenario ?? "default").ToLowerInvariant();
            if (!Scenarios.Contains(scenario)) throw new ArgumentException($"unknown scenario '{scenario}'");

            Prepare(host, scenario);
            const double frame = 1.0 / 60.0;
            var frames = (int)Math.Round(options.SnapshotSeconds / frame);
            for (var i = 0; i < frames; i++)
            {
                Before(host, scenario, i * frame, options.SnapshotSeconds);
                host.Tick(frame);
            }
            Finish(host, scenario);

            // The monitor's Roboto formats are realized on a pool thread (MonitorTextFormats); a one-shot render must not
            // draw any of them in the fallback font. Blocking is fine here: no window, and no XAML render tick to re-enter.
            MonitorTextFormats.WhenWarm().GetAwaiter().GetResult();

            var scale = options.SnapshotScale;
            var device = CanvasDevice.GetSharedDevice();
            using var target = new CanvasRenderTarget(device,
                MonitorRenderer.DesignWidth * scale, MonitorRenderer.DesignHeight * scale, 96f);
            using (var ds = target.CreateDrawingSession())
            {
                ds.Transform = Matrix3x2.CreateScale(scale);
                // Fixed wall clock so the header matches the concept (12:46 PM).
                var now = DateTime.Today.AddHours(12).AddMinutes(46);
                host.Renderer.Draw(ds, host.State, now, host.Time);
            }

            var path = Path.GetFullPath(options.SnapshotPath!);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            target.SaveAsync(path, CanvasBitmapFileFormat.Png).AsTask().GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception ex)
        {
            try
            {
                AppPaths.EnsureRoot();
                File.WriteAllText(Path.Combine(AppPaths.Root, "snapshot-error.log"), ex.ToString());
            }
            catch
            {
            }
            return 1;
        }
    }

    private static void Prepare(MonitorHost host, string scenario)
    {
        var s = host.State;
        switch (scenario)
        {
            case "vtach":
            case "audio_paused":
                host.ApplyPreset("vtach");
                break;
            case "hypoxia":
                host.ApplyPreset("hypoxia");
                break;
            case "leads_off":
                s.Ecg.LeadsOff = true;
                s.Spo2.SensorOff = true;
                break;
            case "ru":
                Strings.Current = "ru";
                s.Settings.LanguageTag = "ru";
                break;
        }
    }

    private static void Before(MonitorHost host, string scenario, double t, double total)
    {
        // Start the NBP measurement 12 s before the end so the snapshot catches the deflation phase.
        if (scenario == "nbp_measuring" && Math.Abs(t - (total - 12.0)) < 0.5 / 60.0) host.NbpStartStop();
        if (scenario == "audio_paused" && Math.Abs(t - (total - 14.0)) < 0.5 / 60.0)
            host.OnSmartKey(SmartKey.AudioPause);
    }

    private static void Finish(MonitorHost host, string scenario)
    {
        var s = host.State.Settings;
        switch (scenario)
        {
            case "privacy": s.PrivacyMode = true; break;
            case "standby": s.Standby = true; break;
            case "frozen": s.Frozen = true; break;
        }
    }
}
