using CommunityToolkit.Mvvm.ComponentModel;

namespace PatientVision.App.ViewModels;

/// <summary>Side effects a committed item needs beyond writing its value (see <see cref="SetupCommitter"/>).</summary>
[Flags]
public enum SetupChange
{
    None = 0,
    /// <summary>Rhythm / leads changed: bump <c>MonitorState.Revision</c> so waveform caches rebuild.</summary>
    Structural = 1,
    /// <summary>Sweep speed, lead or gain changed: the sweep traces restart.</summary>
    Traces = 2,
    /// <summary>Network settings changed: the TCP server restarts.</summary>
    Network = 4,
    /// <summary>UI language changed.</summary>
    Language = 8,
    /// <summary>NBP mode / interval changed: goes through the NBP cycle, not straight into the state.</summary>
    Nbp = 16,
}

/// <summary>
/// One row of a setup dialog. Editors hold a copy of the model value: <see cref="Load"/> takes it (and the
/// baseline), <see cref="Commit"/> writes it back only when the user changed it, so values a controller
/// updates while the dialog is open are not overwritten by stale copies.
/// </summary>
public abstract class SetupItem : ObservableObject
{
    /// <summary>Side effects of committing this item.</summary>
    public SetupChange Change { get; init; }

    /// <summary>True when the editor differs from the value it was loaded with.</summary>
    public virtual bool IsDirty => false;

    /// <summary>False while the editor holds an entry that cannot be committed.</summary>
    public virtual bool IsValid => true;

    /// <summary>Takes the model value into the editor and makes it the baseline.</summary>
    public virtual void Load(SetupContext context)
    {
    }

    /// <summary>Writes a changed value into the model; returns true when something was written.</summary>
    public virtual bool Commit(SetupContext context) => false;

    /// <summary>Re-reads live display text (status lines, button captions).</summary>
    public virtual void Refresh()
    {
    }
}

/// <summary>Base of the editable rows: a caption plus an optional hint line.</summary>
public abstract class SetupField : SetupItem
{
    protected SetupField(string label) => Label = label;

    public string Label { get; }

    public string? Hint { get; init; }
}

/// <summary>Editors that take part in preset staging: the preset is applied to a scratch state built from
/// the editors (<see cref="WriteTo"/>), and its result is read back as edits (<see cref="ReadFrom"/>).</summary>
public interface IStageable
{
    void WriteTo(SetupContext context);

    void ReadFrom(SetupContext context);

    /// <summary>
    /// After a preset was staged: true when the user changed this editor (against its open-time value, or
    /// after staging). Only those editors are written on commit, so fields the preset does not touch keep
    /// their live values (e.g. an NBP result measured while the dialog was open).
    /// </summary>
    bool EditedAroundStaging { get; }
}