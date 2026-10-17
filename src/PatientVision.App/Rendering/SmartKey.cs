namespace PatientVision.App.Rendering;

/// <summary>
/// SmartKeys of the bottom bar, in concept order. Grid: a tall key on the left and right, and two
/// rows of six keys between them. Labels in the concept are illegible; these are the closest real
/// IntelliVue functions to the icons (see docs\spec\visual-spec.md).
/// </summary>
public enum SmartKey
{
    // left tall key
    Standby,

    // top row
    NbpStartStop,
    DrugCalc,
    ZeroIbp,
    MarkEvent,
    ScreenSetup,
    Review,

    // bottom row
    AlarmsReset,
    AudioPause,
    PrivacyMode,
    VolumeSetup,
    AlarmSetup,
    ReLearn,

    // right tall key
    Menu,
}
