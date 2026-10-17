using PatientVision.Core.Domain;
using PatientVision.Core.Localization;

namespace PatientVision.Core.Alarms;

/// <summary>
/// Life cycle of one alarm code: onset delay, the listed <see cref="ActiveAlarm"/>, acknowledgement and
/// IntelliVue latching. A condition must hold for the onset delay before the alarm is listed. When it ends,
/// medium alarms and INOPs disappear; an unacknowledged high alarm stays listed (latched) until Alarms Reset.
/// An alarm superseded by a higher alarm of the same chain (e.g. "HR 150 &gt; 120" under "Extreme Tachy")
/// is removed without latching.
/// </summary>
internal sealed class AlarmSlot
{
    private readonly string? _textKey;
    private readonly string _textFallback;

    public AlarmSlot(string code, AlarmPriority priority, string? parameter, string? textKey = null, string textFallback = "")
    {
        Code = code;
        Priority = priority;
        Parameter = parameter;
        _textKey = textKey;
        _textFallback = textFallback;
        Text = textFallback;
    }

    public string Code { get; }

    public AlarmPriority Priority { get; set; }

    public string? Parameter { get; set; }

    /// <summary>Text used when the alarm is (re)listed; fixed texts refresh themselves on a language change.</summary>
    public string Text { get; set; }

    /// <summary>External alarms only: the controller currently forces this alarm.</summary>
    public bool Forced { get; set; }

    /// <summary>External alarms only: when the controller raised it.</summary>
    public DateTime ForcedAt { get; set; }

    /// <summary>Seconds the raw condition has held without interruption (counts while superseded too).</summary>
    public double Onset { get; private set; }

    /// <summary>The condition is met, its onset delay has elapsed and nothing supersedes it.</summary>
    public bool Present { get; private set; }

    /// <summary>The alarm as listed in <see cref="MonitorState.Alarms"/> (present or latched), else null.</summary>
    public ActiveAlarm? Alarm { get; private set; }

    public bool Step(in AlarmFrame f, bool condition, bool superseded, double delay) =>
        Step(f, condition, superseded, delay, f.Now);

    /// <summary>Advance one frame. Returns true when the listed alarm changed.</summary>
    public bool Step(in AlarmFrame f, bool condition, bool superseded, double delay, DateTime raisedAt)
    {
        if (f.Relabel && _textKey != null) Text = Strings.S(_textKey, _textFallback);

        Onset = condition ? Onset + f.Dt : 0;
        Present = condition && !superseded && Onset >= delay;

        if (Present)
        {
            if (Alarm is null)
            {
                Alarm = new ActiveAlarm(Code, Text, Priority, Parameter, raisedAt);
                return true;
            }
            if (ReferenceEquals(Alarm.Text, Text) && Alarm.Priority == Priority && Alarm.Parameter == Parameter) return false;
            Alarm = Alarm with { Text = Text, Priority = Priority, Parameter = Parameter };
            return true;
        }

        if (Alarm is null) return false;
        if (!superseded && Priority == AlarmPriority.High && !Alarm.Acknowledged) return false; // visual latch
        Alarm = null;
        return true;
    }

    /// <summary>Alarms Reset: drop a latched alarm, acknowledge a present one. Returns true on change.</summary>
    public bool Acknowledge()
    {
        if (Alarm is null) return false;
        if (!Present)
        {
            Alarm = null;
            return true;
        }
        if (Alarm.Acknowledged) return false;
        Alarm = Alarm with { Acknowledged = true };
        return true;
    }

    /// <summary>Forget everything (monitor stopped or in standby).</summary>
    public void Reset()
    {
        Onset = 0;
        Present = false;
        Alarm = null;
    }
}
