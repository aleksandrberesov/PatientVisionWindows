namespace PatientVision.Core.Alarms;

/// <summary>
/// String-catalog keys (shared\i18n\*.json) of every alarm text. Every constant here must exist in
/// en.json and ru.json; a unit test enforces it.
/// </summary>
internal static class AlarmText
{
    // "{label} {value} > {limit}" / "{label} {value} < {limit}", e.g. "HR 135 > 120".
    public const string LimitHigh = "alarm_limit_high";
    public const string LimitLow = "alarm_limit_low";

    public const string Asystole = "alarm_asystole";
    public const string VFibVTach = "alarm_vfib_vtach";
    public const string VTach = "alarm_vtach";
    public const string ExtremeTachy = "alarm_extreme_tachy";
    public const string ExtremeBrady = "alarm_extreme_brady";
    public const string Desat = "alarm_desat";
    public const string Apnea = "alarm_apnea";
    public const string Afib = "alarm_afib";
    public const string PvcHigh = "alarm_pvc_high";
    public const string LeadsOff = "alarm_leads_off";
    public const string Spo2NoSensor = "alarm_spo2_no_sensor";
    public const string NbpFailed = "alarm_nbp_failed";

    // Parameter labels inside limit-alarm texts. T1/T2 use the user-visible labels from the model.
    public const string LabelHr = "alarm_lbl_hr";
    public const string LabelSpo2 = "alarm_lbl_spo2";
    public const string LabelPulse = "alarm_lbl_pulse";
    public const string LabelAbpSys = "alarm_lbl_abp_sys";
    public const string LabelAbpDia = "alarm_lbl_abp_dia";
    public const string LabelAbpMean = "alarm_lbl_abp_mean";
    public const string LabelCvp = "alarm_lbl_cvp";
    public const string LabelPapSys = "alarm_lbl_pap_sys";
    public const string LabelPapDia = "alarm_lbl_pap_dia";
    public const string LabelPapMean = "alarm_lbl_pap_mean";
    public const string LabelPip = "alarm_lbl_pip";
    public const string LabelEtCo2 = "alarm_lbl_etco2";
    public const string LabelAwRr = "alarm_lbl_awrr";
    public const string LabelImCo2 = "alarm_lbl_imco2";
    public const string LabelCco = "alarm_lbl_cco";
    public const string LabelNbpSys = "alarm_lbl_nbp_sys";
    public const string LabelNbpDia = "alarm_lbl_nbp_dia";
    public const string LabelNbpMean = "alarm_lbl_nbp_mean";
    public const string LabelSvo2 = "alarm_lbl_svo2";
}
