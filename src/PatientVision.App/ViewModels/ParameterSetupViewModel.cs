using CommunityToolkit.Mvvm.ComponentModel;
using PatientVision.App.Services;
using PatientVision.App.Views;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;
using PatientVision.Core.Simulation;

namespace PatientVision.App.ViewModels;

/// <summary>
/// Quick setup of one numeric block (tap on "hr", "spo2", "abp", ...): its alarm limits, for NBP the
/// measurement mode / interval and Start/Stop, and its simulated values for the instructor.
/// </summary>
public sealed class ParameterSetupViewModel : ObservableObject
{
    /// <summary>Auto-mode repetition times offered for NBP (IntelliVue set), in minutes.</summary>
    public static readonly IReadOnlyList<int> NbpIntervals = new[] { 1, 2, 3, 5, 10, 15, 20, 30, 45, 60, 90, 120, 240, 480 };

    private readonly SetupContext _context;
    private readonly SetupCallbacks _callbacks;
    private string _message = string.Empty;

    public ParameterSetupViewModel(MonitorState state, AppPrefs prefs, string parameterKey, SetupCallbacks callbacks)
    {
        _context = new SetupContext(state, prefs);
        _callbacks = callbacks;
        Key = ParameterCatalog.IsKnown(parameterKey) ? parameterKey : "hr";
        Title = ParameterCatalog.Title(Key);

        var groups = new List<SetupGroup>();
        var limits = ParameterCatalog.LimitFields(Key);
        if (limits.Count > 0) groups.Add(new SetupGroup(Strings.S("setup_grp_limits", "Alarm limits"), limits));
        if (Key == "nbp") groups.Add(new SetupGroup(Strings.S("setup_grp_nbp_measure", "Measurement"), NbpItems(state)));
        groups.Add(new SetupGroup(Strings.S("setup_grp_sim_values", "Simulated values"), ParameterCatalog.ValueFields(Key)));
        Groups = groups;

        foreach (var item in Items) item.Load(_context);
    }

    public string Key { get; }

    public string Title { get; }

    public IReadOnlyList<SetupGroup> Groups { get; }

    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    private IEnumerable<SetupItem> Items => Groups.SelectMany(g => g.Items);

    public bool Apply()
    {
        var outcome = SetupCommitter.Commit(Items, _context, _callbacks, null);
        if (outcome == CommitOutcome.Invalid)
        {
            Message = Strings.S("setup_msg_invalid", "Some entries are invalid. Correct the highlighted fields.");
            return false;
        }
        return true;
    }

    public void RefreshLive()
    {
        foreach (var item in Items) item.Refresh();
    }

    private SetupItem[] NbpItems(MonitorState state)
    {
        var modes = new[]
        {
            new ChoiceOption(Strings.S("setup_nbp_manual", "Manual"), NbpMode.Manual),
            new ChoiceOption(Strings.S("setup_nbp_auto", "Auto"), NbpMode.Auto),
            new ChoiceOption(Strings.S("setup_nbp_stat", "Stat"), NbpMode.Stat),
        };
        var intervals = NbpIntervals.Contains(state.Nbp.IntervalMinutes)
            ? NbpIntervals
            : NbpIntervals.Append(state.Nbp.IntervalMinutes).Where(i => i is > 0 and <= NbpCycle.MaxIntervalMinutes).Order().ToArray();
        var intervalOptions = intervals.Select(m => new ChoiceOption(
            Strings.F("setup_nbp_interval_value", "{0} min", m), m)).ToArray();

        return new SetupItem[]
        {
            new ChoiceField(Strings.S("setup_nbp_mode", "Mode"), modes,
                c => c.State.Nbp.Mode, (c, v) => { if (v is NbpMode m) c.PendingNbpMode = m; })
                { Change = SetupChange.Nbp },
            new ChoiceField(Strings.S("setup_nbp_interval", "Auto interval"), intervalOptions,
                c => c.State.Nbp.IntervalMinutes, (c, v) => { if (v is int m) c.PendingNbpInterval = m; })
                { Change = SetupChange.Nbp },
            new InfoItem(Strings.S("setup_nbp_status", "Status"), () => NbpStatus(state), InfoTone.Accent),
            new ActionItem(NbpButtonText(state), StartStop, () => _callbacks.NbpStartStop is not null, () => NbpButtonText(state)),
        };
    }

    private void StartStop()
    {
        _callbacks.NbpStartStop?.Invoke();
        RefreshLive();
    }

    private static string NbpButtonText(MonitorState state) => state.Nbp.Measuring
        ? Strings.S("setup_nbp_stop", "Stop NBP")
        : Strings.S("setup_nbp_start", "Start NBP");

    private static string NbpStatus(MonitorState state)
    {
        var nbp = state.Nbp;
        if (nbp.Measuring) return Strings.F("setup_nbp_measuring", "Measuring, cuff {0} mmHg", Math.Round(nbp.CuffPressure));
        return nbp.LastMeasured is { } t
            ? Strings.F("setup_nbp_last", "Last measurement {0}", t.ToString(state.Settings.Use24HourClock ? "HH:mm" : "h:mm tt",
                System.Globalization.CultureInfo.InvariantCulture))
            : Strings.S("setup_nbp_none", "No measurement yet");
    }
}
