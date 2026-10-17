namespace PatientVision.Core.Alarms;

/// <summary>Per-frame inputs shared by every alarm slot during one <see cref="AlarmEngine.Evaluate"/>.</summary>
/// <param name="Dt">Frame time step, seconds (≥ 0).</param>
/// <param name="Now">Wall-clock time stamped on newly raised alarms.</param>
/// <param name="Delay">Onset delay for ordinary physiological alarms and INOPs, seconds.</param>
/// <param name="Relabel">The UI language changed: every text must be re-read from the catalog.</param>
internal readonly record struct AlarmFrame(double Dt, DateTime Now, double Delay, bool Relabel);
