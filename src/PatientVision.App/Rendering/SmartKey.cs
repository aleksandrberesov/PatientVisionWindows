namespace PatientVision.App.Rendering;

/// <summary>
/// SmartKeys of the bottom bar: a tall key on the left and right, and two center rows between them
/// (3 keys in the upper row, 4 keys in the lower row; see docs\spec\visual-spec.md).
/// </summary>
public enum SmartKey
{
    // left tall key
    Standby,

    // top row
    NbpStartStop,
    ZeroIbp,
    MarkEvent,

    // bottom row
    AlarmsReset,
    AudioPause,
    PrivacyMode,
    ReLearn,

    // right tall key
    Menu,
}
