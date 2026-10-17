using System.Globalization;

namespace PatientVision.App.Services;

/// <summary>
/// Command line:
///   --fullscreen              start full screen (F11 toggles, Esc leaves)
///   --kiosk                   full screen, no title bar, always on top
///   --port N                  override the listening port(s) (repeatable)
///   --bind ADDRESS            listening address (default 0.0.0.0; 127.0.0.1 = local only, no firewall prompt)
///   --snapshot PATH           render one frame offscreen to PATH (PNG, design size) and exit
///   --snapshot-seconds S      simulated seconds before the snapshot (default 30, fills the respiratory sweep)
///   --snapshot-scale K        pixel scale of the snapshot (default 1 = 1080x1840)
///   --snapshot-scenario NAME  default | vtach | hypoxia | leads_off | nbp_measuring | audio_paused | privacy |
///                             standby | frozen | ru (see SnapshotRenderer)
///   --lang TAG                UI language (en, ru, ...)
///   --selftest                scripted UI check: opens Main Setup at 3 s and the HR setup at 9 s, logs frame
///                             progress to %LOCALAPPDATA%\PatientVision\selftest.log, exits at 15 s (tools\selftest.ps1)
/// </summary>
public sealed class LaunchOptions
{
    public bool FullScreen { get; private set; }
    public bool Kiosk { get; private set; }
    public List<int> Ports { get; } = new();
    public string? BindAddress { get; private set; }
    public string? SnapshotPath { get; private set; }
    public double SnapshotSeconds { get; private set; } = 30.0;
    public float SnapshotScale { get; private set; } = 1f;
    public string? SnapshotScenario { get; private set; }
    public string? Language { get; private set; }
    public bool SelfTest { get; private set; }

    public static LaunchOptions Parse(string[] args)
    {
        var o = new LaunchOptions();
        for (var i = 1; i < args.Length; i++)
        {
            var a = args[i];
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (a.ToLowerInvariant())
            {
                case "--fullscreen": o.FullScreen = true; break;
                case "--kiosk": o.Kiosk = true; o.FullScreen = true; break;
                case "--port":
                    if (int.TryParse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) && p is > 0 and < 65536)
                        o.Ports.Add(p);
                    break;
                case "--bind": o.BindAddress = Next(); break;
                case "--snapshot": o.SnapshotPath = Next(); break;
                case "--snapshot-seconds":
                    if (double.TryParse(Next(), NumberStyles.Float, CultureInfo.InvariantCulture, out var s)) o.SnapshotSeconds = Math.Clamp(s, 0, 120);
                    break;
                case "--snapshot-scale":
                    if (float.TryParse(Next(), NumberStyles.Float, CultureInfo.InvariantCulture, out var k)) o.SnapshotScale = Math.Clamp(k, 0.25f, 4f);
                    break;
                case "--snapshot-scenario": o.SnapshotScenario = Next(); break;
                case "--lang": o.Language = Next(); break;
                case "--selftest": o.SelfTest = true; break;
            }
        }

        // Environment overrides make the snapshot usable from scripts that cannot pass arguments.
        var envShot = Environment.GetEnvironmentVariable("PATIENTVISION_SNAPSHOT_PATH");
        if (o.SnapshotPath == null && !string.IsNullOrWhiteSpace(envShot)) o.SnapshotPath = envShot;
        return o;
    }
}
