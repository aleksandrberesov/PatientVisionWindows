using PatientVision.Core.Domain;
using PatientVision.Core.Localization;

namespace PatientVision.App.ViewModels;

/// <summary>Free-text editor with optional validation (the error text shows under the box).</summary>
public sealed class TextField : SetupField
{
    private readonly Func<SetupContext, string> _read;
    private readonly Action<SetupContext, string> _write;
    private string _text = string.Empty;
    private string _baseline = string.Empty;
    private string? _error;

    public TextField(string label, Func<SetupContext, string> read, Action<SetupContext, string> write)
        : base(label)
    {
        _read = read;
        _write = write;
    }

    /// <summary>When true, an empty or whitespace-only entry cannot be committed.</summary>
    public bool IsRequired { get; init; }

    /// <summary>Inline marker appended to required field captions.</summary>
    public string RequiredMark => IsRequired ? " *" : string.Empty;

    /// <summary>Returns an error message for an invalid entry, or null.</summary>
    public Func<string, string?>? Validate { get; init; }

    public int MaxLength { get; init; } = 64;

    public string Placeholder { get; init; } = string.Empty;

    public string Text
    {
        get => _text;
        set
        {
            if (!SetProperty(ref _text, value ?? string.Empty)) return;
            Error = EvaluateError(_text.Trim());
            OnPropertyChanged(nameof(IsDirty));
        }
    }

    public string? Error
    {
        get => _error;
        private set
        {
            if (SetProperty(ref _error, value)) OnPropertyChanged(nameof(IsValid));
        }
    }

    public bool IsMissingRequired => IsRequired && string.IsNullOrWhiteSpace(_text);

    public override bool IsValid => _error is null && !IsMissingRequired;

    public override bool IsDirty => !string.Equals(_text.Trim(), _baseline, StringComparison.Ordinal);

    public override void Load(SetupContext context)
    {
        _baseline = (_read(context) ?? string.Empty).Trim();
        Text = _baseline;
        Error = EvaluateError(_baseline);
    }

    public override bool Commit(SetupContext context)
    {
        if (!IsDirty || !IsValid) return false;
        _baseline = _text.Trim();
        _write(context, _baseline);
        OnPropertyChanged(nameof(IsDirty));
        return true;
    }

    private string? EvaluateError(string trimmed)
    {
        if (IsRequired && trimmed.Length == 0) return PatientValidation.RequiredError();
        return Validate?.Invoke(trimmed);
    }
}

/// <summary>On/off switch.</summary>
public sealed class ToggleField : SetupField, IStageable
{
    private readonly Func<SetupContext, bool> _read;
    private readonly Action<SetupContext, bool> _write;
    private bool _isOn;
    private bool _baseline;

    public ToggleField(string label, Func<SetupContext, bool> read, Action<SetupContext, bool> write)
        : base(label)
    {
        _read = read;
        _write = write;
    }

    public string OnText => Strings.S("common_on", "On");

    public string OffText => Strings.S("common_off", "Off");

    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (SetProperty(ref _isOn, value)) OnPropertyChanged(nameof(IsDirty));
        }
    }

    public override bool IsDirty => _isOn != _baseline;

    public override void Load(SetupContext context)
    {
        _baseline = _read(context);
        IsOn = _baseline;
        OnPropertyChanged(nameof(IsDirty));
    }

    public override bool Commit(SetupContext context)
    {
        if (!IsDirty) return false;
        WriteTo(context);
        _baseline = _isOn;
        OnPropertyChanged(nameof(IsDirty));
        return true;
    }

    /// <summary>Writes the switch regardless of the baseline (preset staging).</summary>
    public void WriteTo(SetupContext context) => _write(context, _isOn);

    /// <summary>Takes a model value as an edit, keeping the baseline (preset staging).</summary>
    public void ReadFrom(SetupContext context)
    {
        IsOn = _read(context);
        _staged = _isOn;
    }

    private bool _staged;

    public bool EditedAroundStaging => IsDirty || _isOn != _staged;
}
