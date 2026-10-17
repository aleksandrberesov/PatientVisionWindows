using PatientVision.App.Services;
using PatientVision.App.Views;
using PatientVision.Core.Localization;
using PatientVision.Core.Simulation;

namespace PatientVision.App.ViewModels;

/// <summary>Outcome of <see cref="SetupCommitter.Commit"/>.</summary>
public enum CommitOutcome { Invalid, NoChanges, Applied }

/// <summary>A preset picked in the Simulation page, with the editors it was staged into.</summary>
public sealed record StagedPreset(string Id, IReadOnlyList<IStageable> Editors);

/// <summary>
/// Writes edited setup items into the live state and runs the follow-ups in a fixed order: staged preset
/// first (the user's edits then override it), values, revision bump, language, NBP mode, trace reset,
/// persistence, network restart, preset notification. The Android port follows the same order.
/// </summary>
public static class SetupCommitter
{
    public static CommitOutcome Commit(IEnumerable<SetupItem> items, SetupContext context, SetupCallbacks callbacks, StagedPreset? stagedPreset)
    {
        var list = items as IReadOnlyCollection<SetupItem> ?? items.ToArray();
        if (list.Any(i => !i.IsValid)) return CommitOutcome.Invalid;

        var state = context.State;
        var persistedBefore = AppPrefs.Snapshot(state);
        var changes = SetupChange.None;
        var any = false;
        if (stagedPreset is not null)
        {
            SimulationPresets.Apply(state, stagedPreset.Id);
            // Edits made before or after staging win over the preset (including one that returned a value to
            // what it was before the preset); editors the user never touched are not written, so fields the
            // preset leaves alone keep their live values.
            foreach (var editor in stagedPreset.Editors)
                if (editor.EditedAroundStaging) editor.WriteTo(context);
            changes |= SetupChange.Structural | SetupChange.Traces;
            any = true;
        }

        context.PendingNbpMode = null;
        context.PendingNbpInterval = null;
        foreach (var item in list)
        {
            if (!item.Commit(context)) continue;
            changes |= item.Change;
            any = true;
        }
        if (!any) return CommitOutcome.NoChanges;

        if (changes.HasFlag(SetupChange.Structural)) state.Revision++;

        if (changes.HasFlag(SetupChange.Language))
        {
            Strings.Current = state.Settings.LanguageTag;
            callbacks.LanguageChanged?.Invoke(state.Settings.LanguageTag);
        }

        if (changes.HasFlag(SetupChange.Nbp))
        {
            var interval = context.PendingNbpInterval ?? state.Nbp.IntervalMinutes;
            if (context.PendingNbpMode is { } mode && callbacks.NbpModeChanged is { } nbp)
            {
                nbp(mode, interval);
            }
            else
            {
                // Only the interval changed (or no NBP callback): never re-enter the mode, which would
                // restart a running Stat series.
                if (context.PendingNbpMode is { } m) state.Nbp.Mode = m;
                state.Nbp.IntervalMinutes = Math.Clamp(interval, 1, NbpCycle.MaxIntervalMinutes);
            }
        }

        if (changes.HasFlag(SetupChange.Traces)) callbacks.ResetTraces?.Invoke();

        AppPrefs.SaveChanged(persistedBefore, state, context.Prefs);

        if (changes.HasFlag(SetupChange.Network)) callbacks.ApplyNetwork?.Invoke();
        if (stagedPreset is not null) callbacks.PresetApplied?.Invoke(stagedPreset.Id);
        return CommitOutcome.Applied;
    }
}
