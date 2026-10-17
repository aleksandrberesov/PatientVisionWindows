namespace PatientVision.Core.Waveforms;

/// <summary>
/// Phase accumulator behind every rhythmic source (sinus node, ventricular escape, flutter circuit,
/// ventilator, CPR). The phase advances at <c>rate / 60 / Multiplier</c> cycles per second, so a rate
/// change only changes the speed of the remaining cycle: the phase never jumps and nothing already
/// generated is rewritten. <see cref="Multiplier"/> is the interval factor of the current cycle
/// (1 = nominal; natural RR variability or AF irregularity), chosen when the previous cycle completed.
/// </summary>
internal struct PhaseOscillator
{
    /// <summary>Fraction of the current cycle already elapsed, [0, 1).</summary>
    public double Phase;

    /// <summary>Interval multiplier of the current cycle (> 0).</summary>
    public double Multiplier;

    public PhaseOscillator(double phase)
    {
        Phase = phase;
        Multiplier = 1.0;
    }

    /// <summary>
    /// Advance by <paramref name="dt"/> seconds. Returns true when the cycle completes inside the step;
    /// <paramref name="fireOffset"/> is then the time from the start of the step to the completion. The
    /// caller must follow a completion with <see cref="Continue"/> to start the next cycle.
    /// </summary>
    public bool Step(double dt, double ratePerMin, out double fireOffset)
    {
        fireOffset = 0;
        if (!(ratePerMin > 0)) return false;
        var speed = ratePerMin / 60.0 / Multiplier;
        var next = Phase + speed * dt;
        if (next < 1.0)
        {
            Phase = next;
            return false;
        }

        fireOffset = Math.Max(0, (1.0 - Phase) / speed);
        Phase = 0;
        return true;
    }

    /// <summary>Start the next cycle with a new interval multiplier, crediting the time of the step that
    /// was left after the completion.</summary>
    public void Continue(double multiplier, double secondsIntoCycle, double ratePerMin)
    {
        Multiplier = multiplier > 0 ? multiplier : 1.0;
        Phase = ratePerMin > 0 ? Math.Clamp(secondsIntoCycle * ratePerMin / 60.0 / Multiplier, 0, 0.999) : 0;
    }
}
