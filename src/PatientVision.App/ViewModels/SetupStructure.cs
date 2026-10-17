using CommunityToolkit.Mvvm.Input;

namespace PatientVision.App.ViewModels;

/// <summary>A button row (test sound, open traffic log, NBP start/stop...). The caption may follow live state.</summary>
public sealed class ActionItem : SetupItem
{
    private readonly Func<string>? _textSource;
    private string _text;

    public ActionItem(string text, Action execute, Func<bool>? canExecute = null, Func<string>? textSource = null)
    {
        _text = text;
        _textSource = textSource;
        Command = new RelayCommand(execute, canExecute ?? (() => true));
    }

    public string Text
    {
        get => _text;
        private set => SetProperty(ref _text, value);
    }

    public string? Description { get; init; }

    public IRelayCommand Command { get; }

    public override void Refresh()
    {
        if (_textSource is not null) Text = _textSource();
        Command.NotifyCanExecuteChanged();
    }
}

/// <summary>How an <see cref="InfoItem"/> is emphasized.</summary>
public enum InfoTone { Normal, Secondary, Accent, Warning }

/// <summary>Read-only text row (status line, about text). A text source makes it live (<see cref="Refresh"/>).</summary>
public sealed class InfoItem : SetupItem
{
    private readonly Func<string>? _source;
    private string _text;

    public InfoItem(string label, string text, InfoTone tone = InfoTone.Normal)
    {
        Label = label;
        _text = text;
        Tone = tone;
    }

    public InfoItem(string label, Func<string> source, InfoTone tone = InfoTone.Normal)
        : this(label, source(), tone)
    {
        _source = source;
    }

    /// <summary>Caption on the left; empty for a full-width paragraph.</summary>
    public string Label { get; }

    public InfoTone Tone { get; }

    public string Text
    {
        get => _text;
        set => SetProperty(ref _text, value);
    }

    public override void Refresh()
    {
        if (_source is not null) Text = _source();
    }
}

/// <summary>A titled panel of rows.</summary>
public sealed class SetupGroup
{
    public SetupGroup(string title, IReadOnlyList<SetupItem> items)
    {
        Title = title;
        Items = items;
    }

    public string Title { get; }

    public IReadOnlyList<SetupItem> Items { get; }
}

/// <summary>One page of Main Setup (Patient, Simulation, Alarms, ...).</summary>
public sealed class SetupSection
{
    public SetupSection(string id, string title, string glyph, IReadOnlyList<SetupGroup> groups)
    {
        Id = id;
        Title = title;
        Glyph = glyph;
        Groups = groups;
    }

    /// <summary>Stable id ("patient", "simulation", "alarms", "display", "sound", "network", "about").</summary>
    public string Id { get; }

    public string Title { get; }

    /// <summary>Segoe Fluent Icons / MDL2 glyph of the navigation entry.</summary>
    public string Glyph { get; }

    public IReadOnlyList<SetupGroup> Groups { get; }

    public IEnumerable<SetupItem> Items => Groups.SelectMany(g => g.Items);

    public override string ToString() => Title;
}
