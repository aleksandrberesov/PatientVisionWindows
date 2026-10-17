namespace PatientVision.Core.Alarms;

/// <summary>
/// Stable alarm codes (<see cref="Domain.ActiveAlarm.Code"/>), used on the wire (`monitor_status`) and by tests.
/// Limit alarms are "&lt;PREFIX&gt;_HIGH" / "&lt;PREFIX&gt;_LOW", e.g. "HR_HIGH", "ABP_SYS_LOW".
/// The Android port must use the same codes.
/// </summary>
public static class AlarmCodes
{
    // Red (high-priority) physiological alarms.
    public const string Asystole = "ASYSTOLE";
    public const string VFibVTach = "VFIB_VTACH";
    public const string VTach = "VTACH";
    public const string ExtremeTachy = "EXTREME_TACHY";
    public const string ExtremeBrady = "EXTREME_BRADY";
    public const string Desat = "DESAT";
    public const string Apnea = "APNEA";

    // Yellow (medium-priority) arrhythmia alarms.
    public const string Afib = "AFIB";
    public const string PvcHigh = "PVC_HIGH";

    // Cyan technical alarms (INOPs).
    public const string LeadsOff = "LEADS_OFF";
    public const string Spo2NoSensor = "SPO2_NO_SENSOR";
    public const string NbpFailed = "NBP_FAILED";

    // Limit-alarm prefixes.
    public const string Hr = "HR";
    public const string Spo2 = "SPO2";
    public const string Pulse = "PULSE";
    public const string AbpSys = "ABP_SYS";
    public const string AbpDia = "ABP_DIA";
    public const string AbpMean = "ABP_MEAN";
    public const string Cvp = "CVP";
    public const string PapSys = "PAP_SYS";
    public const string PapDia = "PAP_DIA";
    public const string PapMean = "PAP_MEAN";
    public const string Pip = "PIP";
    public const string EtCo2 = "ETCO2";
    public const string AwRr = "AWRR";
    public const string ImCo2 = "IMCO2";
    public const string Cco = "CCO";
    public const string NbpSys = "NBP_SYS";
    public const string NbpDia = "NBP_DIA";
    public const string NbpMean = "NBP_MEAN";
    public const string T1 = "T1";
    public const string T2 = "T2";
    public const string Svo2 = "SVO2";

    /// <summary>Code of the high-limit alarm for a limit prefix, e.g. High(Hr) == "HR_HIGH".</summary>
    public static string High(string prefix) => prefix + "_HIGH";

    /// <summary>Code of the low-limit alarm for a limit prefix, e.g. Low(Spo2) == "SPO2_LOW".</summary>
    public static string Low(string prefix) => prefix + "_LOW";
}
