using System.Globalization;
using CommunityToolkit.Mvvm.Input;

namespace PatientVision.App.ViewModels;

/// <summary>Range, stepper increment and display precision of a numeric editor.</summary>
public readonly record struct NumberSpec(double Min, double Max, double Step, int Decimals = 0);

/// <summary>
/// Numeric editor shown as [−] value [+] (44 px touch targets) with a typed entry. NaN is "empty": allowed
/// only for optional values (<see cref="AllowEmpty"/>, written back as null). Values are clamped to the
/// spec range and rounded to its precision, so repeated steps never drift.
/// </summary>
public class NumberField : SetupField, IStageable
{
    private readonly Func<SetupContext, double?> _read;
    private readonly Action<SetupContext, double?> _write;
    private double _value = double.NaN;
    private double _staged = double.NaN;
    private double _baseline = double.NaN;

    public NumberField(string label, NumberSpec spec, string unit,
        Func<SetupContext, double?> read, Action<SetupContext, double?> write)
        : base(label)
    {
        Spec = spec;
        Unit = unit;
        _read = read;
        _write = write;
        IncrementCommand = new RelayCommand(() => StepBy(+1));
        DecrementCommand = new RelayCommand(() => StepBy(-1));
    }

    public NumberSpec Spec { get; }

    public double Min => Spec.Min;

    public double Max => Spec.Max;

    public string Unit { get; }

    /// <summary>Optional value: an empty entry is valid and means "not set" / "automatic".</summary>
    public bool AllowEmpty { get; init; }

    /// <summary>Placeholder of an empty optional entry, e.g. "auto".</summary>
    public string EmptyText { get; init; } = string.Empty;

    public IRelayCommand IncrementCommand { get; }

    public IRelayCommand DecrementCommand { get; }

    /// <summary>Current value; NaN when empty.</summary>
    public double Value
    {
        get => _value;
        set
        {
            var v = Normalize(value);
            if (Same(v, _value)) return;
            _value = v;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Text));
            OnPropertyChanged(nameof(IsDirty));
        }
    }

    /// <summary>The entry text. Accepts '.' or ',' as decimal separator; an invalid entry reverts.</summary>
    public string Text
    {
        get => Format(_value);
        set
        {
            var t = (value ?? string.Empty).Trim();
            if (t.Length == 0)
            {
                if (AllowEmpty) Value = double.NaN;
                OnPropertyChanged();
                return;
            }
            if (double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d))
            {
                Value = d;
            }
            OnPropertyChanged(); // re-format (or revert an invalid entry)
        }
    }

    public string Format(double v) => double.IsNaN(v) ? string.Empty : v.ToString("F" + Spec.Decimals, CultureInfo.InvariantCulture);

    public override bool IsDirty => !Same(_value, _baseline);

    public override void Load(SetupContext context)
    {
        _baseline = ToEditor(_read(context));
        _value = _baseline;
        OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(IsDirty));
    }

    public override bool Commit(SetupContext context)
    {
        if (!IsDirty) return false;
        WriteTo(context);
        _baseline = _value;
        OnPropertyChanged(nameof(IsDirty));
        return true;
    }

    /// <summary>Writes the current value regardless of the baseline (preset staging).</summary>
    public void WriteTo(SetupContext context)
    {
        if (double.IsNaN(_value) && !AllowEmpty) return;
        _write(context, double.IsNaN(_value) ? null : _value);
    }

    /// <summary>Takes a value as an edit, keeping the baseline (preset staging).</summary>
    public void ReadFrom(SetupContext context)
    {
        Value = ToEditor(_read(context));
        _staged = _value;
    }

    public bool EditedAroundStaging => IsDirty || !Same(_value, _staged);

    private void StepBy(int direction)
    {
        var start = double.IsNaN(_value) ? (direction > 0 ? Spec.Min : Spec.Max) : _value;
        // Snap to the step grid first, so 37.25 + 0.1 lands on 37.3 rather than 37.35.
        var steps = Math.Round(start / Spec.Step, MidpointRounding.AwayFromZero);
        var snapped = steps * Spec.Step;
        var next = Math.Abs(snapped - start) > Spec.Step * 1e-6 && Math.Sign(snapped - start) == direction
            ? snapped
            : snapped + direction * Spec.Step;
        Value = double.IsNaN(_value) ? start : next;
    }

    private double ToEditor(double? v) => v is { } d && double.IsFinite(d) ? Math.Round(d, Spec.Decimals, MidpointRounding.AwayFromZero) : double.NaN;

    private double Normalize(double v)
    {
        if (double.IsNaN(v)) return AllowEmpty ? double.NaN : _value;
        if (!double.IsFinite(v)) return _value;
        return Math.Round(Math.Clamp(v, Spec.Min, Spec.Max), Spec.Decimals, MidpointRounding.AwayFromZero);
    }

    private static bool Same(double a, double b) =>
        (double.IsNaN(a) && double.IsNaN(b)) || Math.Abs(a - b) < 1e-9;
}

/// <summary>A <see cref="NumberField"/> presented as a slider (volumes 0..10).</summary>
public sealed class SliderField : NumberField
{
    public SliderField(string label, NumberSpec spec, Func<SetupContext, double?> read, Action<SetupContext, double?> write)
        : base(label, spec, string.Empty, read, write)
    {
    }
}
