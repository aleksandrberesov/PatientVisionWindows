using CommunityToolkit.Mvvm.ComponentModel;
using PatientVision.App.Services;
using PatientVision.App.Views;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;
using PatientVision.Core.Simulation;

namespace PatientVision.App.ViewModels;

/// <summary>
/// Main Setup (Menu SmartKey): Patient, Simulation, Alarms, Display, Sound, Network and About pages over
/// one live <see cref="MonitorState"/>. Edits stay in the editors until <see cref="Apply"/>; Cancel simply
/// drops the view model. A preset picked on the Simulation page is staged into the editors (shown as edits)
/// and applied together with them.
/// </summary>
public sealed class MainSetupViewModel : ObservableObject
{
    private readonly SetupContext _context;
    private readonly SetupCallbacks _callbacks;
    private readonly ChoiceField _presetPicker;
    private readonly InfoItem _presetStatus;
    private readonly List<IStageable> _simulationEditors = new();
    private SetupSection _selected;
    private string _message = string.Empty;
    private bool _isMessageError;
    private string? _stagedPresetId;

    public MainSetupViewModel(MonitorState state, AppPrefs prefs, SetupCallbacks callbacks, string? initialSection = null)
    {
        _context = new SetupContext(state, prefs);
        _callbacks = callbacks;

        _presetPicker = ChoiceField.Unbound(Strings.S("setup_preset", "Preset"),
            SimulationPresets.All.Select(p => new ChoiceOption(p.Name, p.Id)).ToArray());
        _presetStatus = new InfoItem(string.Empty, Strings.S("setup_preset_hint",
            "Loads the preset's vital signs into the fields below; OK or Apply puts them on the monitor."), InfoTone.Secondary);

        var alarmVolume = SetupPages.AlarmVolume();
        Sections = new[]
        {
            new SetupSection("patient", Strings.S("setup_section_patient", "Patient"), "\uE77B", SetupPages.Patient()),
            new SetupSection("simulation", Strings.S("setup_section_simulation", "Simulation"), "\uE9D9", SimulationGroups()),
            new SetupSection("alarms", Strings.S("setup_section_alarms", "Alarms"), "\uEA8F", SetupPages.Alarms(alarmVolume)),
            new SetupSection("display", Strings.S("setup_section_display", "Display"), "\uE7F4", SetupPages.Display()),
            new SetupSection("sound", Strings.S("setup_section_sound", "Sound"), "\uE767", SoundGroups(alarmVolume)),
            new SetupSection("network", Strings.S("setup_section_network", "Network"), "\uE968", NetworkGroups()),
            new SetupSection("about", Strings.S("setup_section_about", "About"), "\uE946",
                SetupPages.About(AppVersion, AppPaths.Root)),
        };

        foreach (var item in AllItems) item.Load(_context);
        _selected = Sections.FirstOrDefault(s => string.Equals(s.Id, initialSection, StringComparison.OrdinalIgnoreCase)) ?? Sections[0];
    }

    public static string AppVersion =>
        typeof(MainSetupViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    public string Title => Strings.S("setup_title", "Main Setup");

    public IReadOnlyList<SetupSection> Sections { get; }

    public SetupSection SelectedSection
    {
        get => _selected;
        set
        {
            if (value is null || !SetProperty(ref _selected, value)) return;
            SetMessage(string.Empty);
            RefreshLive();
        }
    }

    /// <summary>Feedback line of the footer ("Changes applied", validation errors).</summary>
    public string Message
    {
        get => _message;
        set => SetProperty(ref _message, value ?? string.Empty);
    }

    /// <summary>True when <see cref="Message"/> reports a validation failure (rendered in error red).</summary>
    public bool IsMessageError
    {
        get => _isMessageError;
        private set => SetProperty(ref _isMessageError, value);
    }

    /// <summary>Updates the footer message and its severity together.</summary>
    public void SetMessage(string? message, bool isError = false)
    {
        IsMessageError = isError;
        Message = message ?? string.Empty;
    }

    /// <summary>First section holding an entry that cannot be committed, if any.</summary>
    public SetupSection? FirstInvalidSection => Sections.FirstOrDefault(s => s.Items.Any(i => !i.IsValid));

    /// <summary>Raised after a commit that changed the UI language: the view rebuilds its texts.</summary>
    public event Action? LanguageApplied;

    private IEnumerable<SetupItem> AllItems => Sections.SelectMany(s => s.Items).Distinct();

    /// <summary>Commits the edits. Returns false (and sets <see cref="Message"/>) when an entry is invalid.</summary>
    public bool Apply()
    {
        var language = _context.State.Settings.LanguageTag;
        var staged = _stagedPresetId is { } id ? new StagedPreset(id, _simulationEditors) : null;
        var outcome = SetupCommitter.Commit(AllItems, _context, _callbacks, staged);
        if (outcome == CommitOutcome.Invalid)
        {
            var hasMissingRequired = AllItems.OfType<TextField>().Any(t => t.IsMissingRequired);
            var hasOtherInvalid = AllItems.Any(i => !i.IsValid && i is not TextField { IsMissingRequired: true });
            SetMessage(
                hasMissingRequired && !hasOtherInvalid
                    ? Strings.S("setup_msg_required", "Fill in all required fields.")
                    : Strings.S("setup_msg_invalid", "Some entries are invalid. Correct the highlighted fields."),
                isError: true);
            return false;
        }

        _stagedPresetId = null;
        _presetStatus.Text = Strings.S("setup_preset_hint",
            "Loads the preset's vital signs into the fields below; OK or Apply puts them on the monitor.");
        SetMessage(outcome == CommitOutcome.Applied
            ? Strings.S("setup_msg_applied", "Changes applied.")
            : Strings.S("setup_msg_no_changes", "No changes to apply."));
        RefreshLive();
        if (!string.Equals(language, _context.State.Settings.LanguageTag, StringComparison.Ordinal)) LanguageApplied?.Invoke();
        return true;
    }

    /// <summary>Re-reads live status lines and button captions (network status, ...).</summary>
    public void RefreshLive()
    {
        foreach (var item in _selected.Items) item.Refresh();
    }

    private SetupGroup[] SimulationGroups()
    {
        var groups = new List<SetupGroup>
        {
            new(Strings.S("setup_grp_preset", "Clinical preset"), new SetupItem[]
            {
                _presetPicker,
                new ActionItem(Strings.S("setup_preset_load", "Load preset"), StagePreset),
                _presetStatus,
            }),
        };
        foreach (var key in ParameterCatalog.Keys)
        {
            var fields = ParameterCatalog.ValueFields(key);
            _simulationEditors.AddRange(fields.OfType<IStageable>());
            groups.Add(new SetupGroup(ParameterCatalog.Title(key), fields));
        }
        return groups.ToArray();
    }

    /// <summary>
    /// Applies the picked preset to a scratch state built from the current editors and reads the result
    /// back into them, so the user sees (and can still adjust) the preset before committing it.
    /// </summary>
    private void StagePreset()
    {
        if (_presetPicker.SelectedValue is not string id) return;
        var scratch = new SetupContext(new MonitorState(), _context.Prefs);
        foreach (var editor in _simulationEditors) editor.WriteTo(scratch);
        if (!SimulationPresets.TryApply(scratch.State, id)) return;
        foreach (var editor in _simulationEditors) editor.ReadFrom(scratch);
        _stagedPresetId = id;
        _presetStatus.Text = Strings.F("setup_preset_staged",
            "Preset \"{0}\" loaded. Press OK or Apply to put it on the monitor.", _presetPicker.Options[_presetPicker.SelectedIndex].Label);
        SetMessage(string.Empty);
    }

    private SetupGroup[] SoundGroups(SliderField alarmVolume) => new[]
    {
        new SetupGroup(Strings.S("setup_grp_volume", "Volume"), new SetupItem[]
        {
            alarmVolume,
            SetupPages.QrsVolume(),
            SetupPages.QrsTone(),
            new ActionItem(Strings.S("setup_test_sound", "Test sound"), () => _callbacks.TestSound?.Invoke(),
                () => _callbacks.TestSound is not null)
            {
                Description = Strings.S("setup_test_sound_hint", "Plays at the applied volumes; press Apply first to hear new settings."),
            },
        }),
    };

    private SetupGroup[] NetworkGroups()
    {
        var status = new InfoItem(Strings.S("net_setup_status", "Status"),
            () => _callbacks.NetworkStatus?.Invoke() ?? Strings.S("net_setup_status_unknown", "Status not available"),
            InfoTone.Accent);
        return new[]
        {
            new SetupGroup(Strings.S("net_setup_grp_server", "TCP server"), new SetupItem[]
            {
                status,
                NetworkFields.Ports(),
                NetworkFields.BindAddress(),
                NetworkFields.AutoStart(),
            }),
            new SetupGroup(Strings.S("net_setup_grp_relay", "Relay to upstream server"), new SetupItem[]
            {
                new InfoItem(string.Empty, Strings.S("net_setup_relay_hint",
                    "Clients connecting to the relay port are forwarded to the upstream server. Leave the host empty to disable."),
                    InfoTone.Secondary),
                NetworkFields.UpstreamHost(),
                NetworkFields.UpstreamPort(),
                NetworkFields.RelayPort(),
            }),
            new SetupGroup(Strings.S("net_setup_grp_actions", "Server control"), new SetupItem[]
            {
                new ActionItem(Strings.S("net_setup_apply", "Apply and restart server"), ApplyNetworkNow,
                    () => _callbacks.ApplyNetwork is not null),
                new ActionItem(Strings.S("net_setup_open_log", "Open traffic log"), () => _callbacks.OpenTrafficLog?.Invoke(),
                    () => _callbacks.OpenTrafficLog is not null),
            }),
        };
    }

    /// <summary>Saves the network page (only) and restarts the server, even when nothing changed.</summary>
    private void ApplyNetworkNow()
    {
        var network = Sections.First(s => s.Id == "network").Items.ToArray();
        if (network.Any(i => !i.IsValid))
        {
            SetMessage(Strings.S("setup_msg_invalid", "Some entries are invalid. Correct the highlighted fields."), isError: true);
            return;
        }
        foreach (var item in network) item.Commit(_context);
        _callbacks.ApplyNetwork?.Invoke();
        SetMessage(Strings.S("net_setup_restarted", "Server restarted with the new settings."));
        RefreshLive();
    }
}
