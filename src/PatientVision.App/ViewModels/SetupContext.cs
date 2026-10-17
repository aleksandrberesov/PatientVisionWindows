using PatientVision.App.Services;
using PatientVision.Core.Domain;

namespace PatientVision.App.ViewModels;

/// <summary>
/// What setup items read from and write to: the monitor state (live, or a scratch copy while a preset is
/// staged) and the preferences. NBP mode/interval edits are collected here instead of being written to
/// the state, because they must go through the NBP cycle (<see cref="SetupChange.Nbp"/>).
/// </summary>
public sealed class SetupContext
{
    public SetupContext(MonitorState state, AppPrefs prefs)
    {
        State = state;
        Prefs = prefs;
    }

    public MonitorState State { get; }

    public AppPrefs Prefs { get; }

    public NbpMode? PendingNbpMode { get; set; }

    public int? PendingNbpInterval { get; set; }
}
