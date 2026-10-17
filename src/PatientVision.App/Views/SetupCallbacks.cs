using PatientVision.Core.Domain;

namespace PatientVision.App.Views;

/// <summary>
/// Integration seam between the setup dialogs and the composition root (MonitorHost). Every member is
/// optional; a missing one disables the matching button or falls back to writing the state directly.
/// All are invoked on the UI thread.
/// </summary>
public sealed class SetupCallbacks
{
    /// <summary>Restart the TCP server from the network settings now stored in <c>AppPrefs</c>.</summary>
    public Action? ApplyNetwork;

    /// <summary>One-line server status for the Network page (e.g. <c>MonitorServerStatus.Describe()</c>).</summary>
    public Func<string>? NetworkStatus;

    /// <summary>Open (or bring forward) the server traffic log window.</summary>
    public Action? OpenTrafficLog;

    /// <summary>Play a short alarm + QRS sample at the applied volumes.</summary>
    public Action? TestSound;

    /// <summary>Clear the sweep traces (sweep speed, lead, gain or rhythm preset changed).</summary>
    public Action? ResetTraces;

    /// <summary>The UI language changed (already set in <c>Strings.Current</c> and the state).</summary>
    public Action<string>? LanguageChanged;

    /// <summary>A simulation preset (id) was applied to the live state.</summary>
    public Action<string>? PresetApplied;

    /// <summary>Start or stop an NBP measurement (<c>NbpCycle.StartStop(state, now)</c>).</summary>
    public Action? NbpStartStop;

    /// <summary>NBP mode / auto interval (minutes) changed (<c>NbpCycle.SetMode(state, mode, interval, now)</c>).
    /// When null, the dialog writes <c>NbpState.Mode</c> / <c>IntervalMinutes</c> directly.</summary>
    public Action<NbpMode, int>? NbpModeChanged;
}
