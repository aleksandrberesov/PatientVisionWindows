using System.ComponentModel;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;

namespace PatientVision.App.ViewModels;

/// <summary>
/// Alarm limit row: low and high steppers plus an on/off switch. Raising the low limit above the high one
/// pushes the high limit up with it (and vice versa), so an inverted pair can never be committed.
/// </summary>
public sealed class LimitField : SetupField
{
    private readonly AlarmLimitDef _def;
    private bool _enabled;
    private bool _baselineEnabled;
    private bool _coupling;

    public LimitField(AlarmLimitDef def)
        : base(def.Label)
    {
        _def = def;
        var spec = new NumberSpec(def.Min, def.Max, def.Step, def.Decimals);
        Low = new NumberField(Strings.S("setup_limit_low", "Low"), spec, def.Unit,
            c => def.Get(c.State.Limits).Low, (c, v) => { if (v is { } d) def.Get(c.State.Limits).Low = d; });
        High = new NumberField(Strings.S("setup_limit_high", "High"), spec, def.Unit,
            c => def.Get(c.State.Limits).High, (c, v) => { if (v is { } d) def.Get(c.State.Limits).High = d; });
        Low.PropertyChanged += OnBoundChanged;
        High.PropertyChanged += OnBoundChanged;
    }

    public string Id => _def.Id;

    public string Unit => _def.Unit;

    public NumberField Low { get; }

    public NumberField High { get; }

    public string OnText => Strings.S("common_on", "On");

    public string OffText => Strings.S("common_off", "Off");

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (SetProperty(ref _enabled, value)) OnPropertyChanged(nameof(IsDirty));
        }
    }

    public override bool IsDirty => Low.IsDirty || High.IsDirty || _enabled != _baselineEnabled;

    public override void Load(SetupContext context)
    {
        _coupling = true;
        Low.Load(context);
        High.Load(context);
        _coupling = false;
        _baselineEnabled = _def.Get(context.State.Limits).Enabled;
        Enabled = _baselineEnabled;
        OnPropertyChanged(nameof(IsDirty));
    }

    public override bool Commit(SetupContext context)
    {
        if (!IsDirty) return false;
        var limit = _def.Get(context.State.Limits);
        // Write back only the parts the user edited, so a bound a controller changed while the dialog was
        // open survives; then keep the pair ordered in favour of the bound the user touched.
        var lowDirty = Low.IsDirty;
        var highDirty = High.IsDirty;
        if (lowDirty) limit.Low = Low.Value;
        if (highDirty) limit.High = High.Value;
        if (_enabled != _baselineEnabled) limit.Enabled = _enabled;
        if (limit.Low > limit.High)
        {
            if (lowDirty) limit.High = limit.Low;
            else limit.Low = limit.High;
        }
        Load(context);
        return true;
    }

    private void OnBoundChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(NumberField.Value)) return;
        if (!_coupling)
        {
            _coupling = true;
            if (ReferenceEquals(sender, Low) && Low.Value > High.Value) High.Value = Low.Value;
            else if (ReferenceEquals(sender, High) && High.Value < Low.Value) Low.Value = High.Value;
            _coupling = false;
        }
        OnPropertyChanged(nameof(IsDirty));
    }
}

/// <summary>One adjustable entry of <see cref="AlarmLimits"/>: range, step and display precision.</summary>
public sealed record AlarmLimitDef(string Id, string Label, string Unit, Func<AlarmLimits, AlarmLimit> Get,
    double Min, double Max, double Step, int Decimals = 0);
