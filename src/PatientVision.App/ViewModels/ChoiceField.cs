namespace PatientVision.App.ViewModels;

/// <summary>One entry of a <see cref="ChoiceField"/>.</summary>
public sealed record ChoiceOption(string Label, object? Value)
{
    public override string ToString() => Label;
}

/// <summary>
/// Drop-down editor over a fixed option list. A model value that is not in the list selects the nearest
/// option through <c>match</c> (e.g. the concept's 100.7 px/s sweep shows as "25 mm/s") without marking
/// the field changed: only a user selection writes the option's value.
/// </summary>
public sealed class ChoiceField : SetupField, IStageable
{
    private readonly Func<SetupContext, object?>? _read;
    private readonly Action<SetupContext, object?>? _write;
    private readonly Func<IReadOnlyList<ChoiceOption>, object?, int>? _match;
    private int _selectedIndex = -1;
    private int _staged = -1;
    private int _baseline = -1;

    public ChoiceField(string label, IReadOnlyList<ChoiceOption> options,
        Func<SetupContext, object?>? read, Action<SetupContext, object?>? write,
        Func<IReadOnlyList<ChoiceOption>, object?, int>? match = null)
        : base(label)
    {
        Options = options;
        _read = read;
        _write = write;
        _match = match;
        if (read is null && options.Count > 0) _selectedIndex = _baseline = 0;
    }

    /// <summary>A picker that is not bound to the model (e.g. the preset list); never dirty.</summary>
    public static ChoiceField Unbound(string label, IReadOnlyList<ChoiceOption> options) => new(label, options, null, null);

    public IReadOnlyList<ChoiceOption> Options { get; }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            // A ComboBox reports -1 while its items are being replaced; keep the last real choice.
            if (value < 0 || value >= Options.Count) return;
            if (SetProperty(ref _selectedIndex, value)) OnPropertyChanged(nameof(IsDirty));
        }
    }

    public object? SelectedValue => _selectedIndex >= 0 ? Options[_selectedIndex].Value : null;

    public override bool IsDirty => _read is not null && _selectedIndex != _baseline;

    public override void Load(SetupContext context)
    {
        if (_read is null) return;
        _baseline = IndexOf(_read(context));
        _selectedIndex = _baseline;
        OnPropertyChanged(nameof(SelectedIndex));
        OnPropertyChanged(nameof(IsDirty));
    }

    public override bool Commit(SetupContext context)
    {
        if (!IsDirty) return false;
        WriteTo(context);
        _baseline = _selectedIndex;
        OnPropertyChanged(nameof(IsDirty));
        return true;
    }

    /// <summary>Writes the selection regardless of the baseline (preset staging).</summary>
    public void WriteTo(SetupContext context)
    {
        if (_write is not null && _selectedIndex >= 0) _write(context, Options[_selectedIndex].Value);
    }

    /// <summary>Takes a model value as an edit, keeping the baseline (preset staging).</summary>
    public void ReadFrom(SetupContext context)
    {
        if (_read is null) return;
        var index = IndexOf(_read(context));
        if (index >= 0) SelectedIndex = index;
        _staged = _selectedIndex;
    }

    public bool EditedAroundStaging => IsDirty || _selectedIndex != _staged;

    private int IndexOf(object? value)
    {
        for (var i = 0; i < Options.Count; i++)
        {
            if (Equals(Options[i].Value, value)) return i;
        }
        return _match?.Invoke(Options, value) ?? -1;
    }

    /// <summary>Nearest-value matcher for options whose values are doubles.</summary>
    public static int NearestDouble(IReadOnlyList<ChoiceOption> options, object? value)
    {
        if (value is not double v) return -1;
        var best = -1;
        var bestDistance = double.MaxValue;
        for (var i = 0; i < options.Count; i++)
        {
            if (options[i].Value is not double o) continue;
            var d = Math.Abs(o - v);
            if (d < bestDistance)
            {
                best = i;
                bestDistance = d;
            }
        }
        return best;
    }
}
