using PatientVision.Core.Domain;

namespace PatientVision.App.Audio;

/// <summary>One tone pulse of an alarm burst: start offset from the burst start and pitch.</summary>
internal readonly record struct AlarmPulse(double Start, double FrequencyHz);

/// <summary>
/// IEC 60601-1-8 style auditory alarm signal: a burst of equal-length pulses repeated every
/// <see cref="Cycle"/> seconds (burst start to burst start). Each pulse has raised-cosine rise and fall
/// ramps of 20 % of its length, which gives a 10-90 % rise time of ~15 % of the pulse duration measured
/// at 50 % amplitude (standard: 10-20 %). Widths and gaps below are the full (0 to 0) extents.
/// Times in seconds. The Android port replicates these tables verbatim.
/// </summary>
internal sealed class AlarmPattern
{
    private const double RampFraction = 0.20;
    private const double A5 = 880.0;
    private const double B5 = 987.77;
    private const double E5 = 659.25;
    private const double A4 = 440.0;

    /// <summary>
    /// High priority (red): 10 pulses in the 3+2 / 3+2 rhythm on a 200 ms slot grid, 120 ms long.
    /// At 50 % amplitude: duration 96 ms, spacing 104 ms (standard: 75-200 / 50-125 ms), 3rd-4th
    /// spacing 304 ms = 2*spacing + duration, 5th-6th spacing 504 ms (standard: 0.35-1.3 s).
    /// A5/B5 pitches. Repeats every 7 s.
    /// </summary>
    public static readonly AlarmPattern High = new(
        pulseWidth: 0.120,
        cycle: 7.0,
        new AlarmPulse(0.00, A5), new AlarmPulse(0.20, A5), new AlarmPulse(0.40, A5),
        new AlarmPulse(0.80, B5), new AlarmPulse(1.00, B5),
        new AlarmPulse(1.60, A5), new AlarmPulse(1.80, A5), new AlarmPulse(2.00, A5),
        new AlarmPulse(2.40, B5), new AlarmPulse(2.60, B5));

    /// <summary>Medium priority (yellow): 3 pulses 200 ms long, 150 ms apart (at 50 % amplitude:
    /// duration 160 ms, spacing 190 ms; standard: 125-250 ms each), E5, repeating every 18 s.</summary>
    public static readonly AlarmPattern Medium = new(
        pulseWidth: 0.200,
        cycle: 18.0,
        new AlarmPulse(0.00, E5), new AlarmPulse(0.35, E5), new AlarmPulse(0.70, E5));

    /// <summary>Technical alarm (INOP, cyan): low-priority style double low tone, A4, every 20 s.</summary>
    public static readonly AlarmPattern Inop = new(
        pulseWidth: 0.200,
        cycle: 20.0,
        new AlarmPulse(0.00, A4), new AlarmPulse(0.35, A4));

    private AlarmPattern(double pulseWidth, double cycle, params AlarmPulse[] pulses)
    {
        PulseWidth = pulseWidth;
        Ramp = pulseWidth * RampFraction;
        Cycle = cycle;
        Pulses = pulses;
    }

    public double PulseWidth { get; }

    public double Ramp { get; }

    public double Cycle { get; }

    public IReadOnlyList<AlarmPulse> Pulses { get; }

    public static AlarmPattern For(AlarmPriority priority) => priority switch
    {
        AlarmPriority.High => High,
        AlarmPriority.Medium => Medium,
        _ => Inop,
    };
}
