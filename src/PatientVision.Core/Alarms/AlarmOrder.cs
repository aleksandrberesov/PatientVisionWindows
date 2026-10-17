using PatientVision.Core.Domain;

namespace PatientVision.Core.Alarms;

/// <summary>Display order of <see cref="MonitorState.Alarms"/>: highest priority first, then newest.</summary>
internal static class AlarmOrder
{
    /// <summary>
    /// Stable, allocation-free insertion sort (the list holds a handful of alarms). Ties keep the input
    /// order, which is the engine's clinical ranking (Asystole before VFib/VTach before Desat ...).
    /// </summary>
    public static void Sort(List<ActiveAlarm> list)
    {
        for (var i = 1; i < list.Count; i++)
        {
            var item = list[i];
            var j = i - 1;
            while (j >= 0 && Compare(list[j], item) > 0)
            {
                list[j + 1] = list[j];
                j--;
            }
            list[j + 1] = item;
        }
    }

    public static int Compare(ActiveAlarm x, ActiveAlarm y)
    {
        // Integer compare: Enum.CompareTo(object) would box on every call.
        var c = ((int)y.Priority).CompareTo((int)x.Priority);
        return c != 0 ? c : y.RaisedAt.CompareTo(x.RaisedAt);
    }
}
