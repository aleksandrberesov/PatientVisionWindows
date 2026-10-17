using PatientVision.Core.Domain;
using Windows.UI;

namespace PatientVision.App.Rendering;

/// <summary>Numeric blocks that can carry an alarm highlight (ActiveAlarm.Parameter keys).</summary>
public enum AlarmParam { Hr, Spo2, Abp, Cvp, Pap, Paw, Flow, Co2, Cco, Nbp, Temp, Svo2, Pvc, Count }

/// <summary>
/// Per-frame alarm presentation: the top alarm for the header and, per parameter, whether its
/// numeric is currently flashing. Unacknowledged High / Medium alarms flash at 1 Hz (on for the
/// first half of every second of animation time); acknowledged alarms and INOPs do not flash.
/// </summary>
public sealed class AlarmVisuals
{
    /// <summary>Flash period of an alarming numeric (1 Hz, 50 % duty).</summary>
    public const long BlinkPeriodMs = 1000;

    private readonly AlarmPriority[] _priority = new AlarmPriority[(int)AlarmParam.Count];
    private readonly bool[] _active = new bool[(int)AlarmParam.Count];
    private readonly Dictionary<(string, AlarmPriority), string> _messages = new();
    private bool _blinkOn;

    public ActiveAlarm? Top { get; private set; }

    /// <summary>Number of active alarms besides <see cref="Top"/>.</summary>
    public int MoreCount { get; private set; }

    public void Update(MonitorState state, double animationTime)
    {
        Array.Clear(_active);
        // Whole milliseconds, so a clock that is a hair below a full second (accumulated 1/60 s
        // frames) still starts the "on" half.
        var ms = (long)Math.Round(animationTime * 1000.0);
        _blinkOn = ms % BlinkPeriodMs < BlinkPeriodMs / 2;
        ActiveAlarm? top = null;
        var alarms = state.Alarms;
        for (var i = 0; i < alarms.Count; i++)
        {
            var a = alarms[i];
            if (top == null || a.Priority > top.Priority) top = a;
            if (a.Acknowledged || a.Priority == AlarmPriority.Inop) continue;
            var p = Parse(a.Parameter);
            if (p == AlarmParam.Count) continue;
            var idx = (int)p;
            if (!_active[idx] || a.Priority > _priority[idx])
            {
                _active[idx] = true;
                _priority[idx] = a.Priority;
            }
        }
        Top = top;
        MoreCount = Math.Max(0, alarms.Count - 1);
    }

    /// <summary>True while <paramref name="param"/>'s numeric is in the "on" half of its flash.</summary>
    public bool Highlight(AlarmParam param, out Color box, out Color text)
    {
        var idx = (int)param;
        if (_active[idx] && _blinkOn)
        {
            var high = _priority[idx] == AlarmPriority.High;
            box = high ? MonitorPalette.AlarmHigh : MonitorPalette.AlarmMedium;
            text = high ? MonitorPalette.AlarmHighText : MonitorPalette.AlarmMediumText;
            return true;
        }
        box = default;
        text = default;
        return false;
    }

    /// <summary>Header text with the IntelliVue priority prefix ("***" high, "**" medium).</summary>
    public string Message(ActiveAlarm alarm)
    {
        var key = (alarm.Text, alarm.Priority);
        if (_messages.TryGetValue(key, out var s)) return s;
        var prefix = alarm.Priority switch { AlarmPriority.High => "***", AlarmPriority.Medium => "**", _ => "" };
        s = alarm.Text.StartsWith('*') ? alarm.Text : prefix + alarm.Text;
        if (_messages.Count > 256) _messages.Clear();
        _messages[key] = s;
        return s;
    }

    private static readonly Dictionary<string, AlarmParam> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hr"] = AlarmParam.Hr,
        ["spo2"] = AlarmParam.Spo2,
        ["pulse"] = AlarmParam.Spo2,
        ["abp"] = AlarmParam.Abp,
        ["cvp"] = AlarmParam.Cvp,
        ["pap"] = AlarmParam.Pap,
        ["paw"] = AlarmParam.Paw,
        ["flow"] = AlarmParam.Flow,
        ["co2"] = AlarmParam.Co2,
        ["etco2"] = AlarmParam.Co2,
        ["cco"] = AlarmParam.Cco,
        ["nbp"] = AlarmParam.Nbp,
        ["temp"] = AlarmParam.Temp,
        ["svo2"] = AlarmParam.Svo2,
        ["pvc"] = AlarmParam.Pvc,
    };

    /// <summary>Parameter key (case-insensitive) → block; <see cref="AlarmParam.Count"/> when unknown.</summary>
    public static AlarmParam Parse(string? key) =>
        key != null && Keys.TryGetValue(key, out var p) ? p : AlarmParam.Count;
}
