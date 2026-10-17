using PatientVision.Core.Alarms;
using PatientVision.Core.Domain;

namespace PatientVision.Core.Tests.Alarms;

/// <summary>A monitor state, an alarm engine (no onset delay by default) and a test clock.</summary>
internal sealed class AlarmHarness
{
    public static readonly DateTime T0 = new(2026, 10, 17, 12, 0, 0);

    public AlarmHarness(double onsetDelay = 0, double apneaDelay = 20)
    {
        Engine = new AlarmEngine { OnsetDelaySeconds = onsetDelay, ApneaDelaySeconds = apneaDelay };
    }

    public MonitorState State { get; } = new();

    public AlarmEngine Engine { get; }

    public DateTime Now { get; private set; } = T0;

    public List<ActiveAlarm> Alarms => State.Alarms;

    /// <summary>Evaluate frames of <paramref name="dt"/> for <paramref name="seconds"/> (at least one frame).</summary>
    public AlarmHarness Run(double seconds = 0, double dt = 0.1)
    {
        var frames = Math.Max(1, (int)Math.Round(seconds / dt));
        for (var i = 0; i < frames; i++)
        {
            Now = Now.AddSeconds(seconds > 0 ? dt : 0);
            Engine.Evaluate(State, seconds > 0 ? dt : 0, Now);
        }
        return this;
    }

    public void Reset() => Engine.AlarmsReset(State, Now);

    public ActiveAlarm? Find(string code) => State.Alarms.Find(a => a.Code == code);

    public string[] Codes() => State.Alarms.ConvertAll(a => a.Code).ToArray();
}
