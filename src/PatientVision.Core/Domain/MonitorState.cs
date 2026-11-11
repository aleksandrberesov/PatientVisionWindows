namespace PatientVision.Core.Domain;

// The single mutable model the monitor draws from. Every default reproduces the concept screen
// (Concept\Screenshot 2026-09-25 210409.png), so a freshly started monitor with no controller
// connected looks exactly like the concept.
//
// Threading: owned by the UI thread. Network handlers marshal onto the UI thread before mutating
// (see MonitorStateApplier); the renderer and the waveform engine read it once per frame.

public enum PatientCategory { Adult, Pediatric, Neonatal }

public enum EcgRhythm
{
    Sinus,
    AtrialFibrillation,
    AtrialFlutter,
    Svt,
    VentricularTachycardia,
    VentricularFibrillation,
    Torsades,
    Asystole,
    CompleteAvBlock,
    Paced,
    /// <summary>Recorded rhythm received over TCP (CardioSimulator `rhythm` message), played in a loop.</summary>
    Recorded,
}

public enum CapnoShape { Normal = 0, SharkFin = 1, Irregular = 2 }

public enum NbpMode { Manual, Auto, Stat }

public enum AlarmPriority
{
    /// <summary>Cyan technical alarm (INOP), e.g. "LEADS OFF".</summary>
    Inop = 0,
    /// <summary>Yellow medium-priority physiological alarm, shown as "**TEXT".</summary>
    Medium = 1,
    /// <summary>Red high-priority physiological alarm, shown as "***TEXT".</summary>
    High = 2,
}

/// <summary>Monitor-wide alarm audio state, driven by the SmartKeys.</summary>
public enum AlarmAudioState { Normal, Paused, Off }

public sealed class PatientInfo
{
    public string Name { get; set; } = "John Smith";
    public string Bed { get; set; } = "ICU 25";
    /// <summary>Top-left status line of the header (care unit / monitor name).</summary>
    public string Unit { get; set; } = "Critical Care Unit";
    public string Mrn { get; set; } = "";
    public PatientCategory Category { get; set; } = PatientCategory.Adult;
    public double? AgeYears { get; set; }
    public double? WeightKg { get; set; }
    public double? HeightCm { get; set; }
    /// <summary>0 male, 1 female (NeoCryBaby wire convention).</summary>
    public int? Gender { get; set; }
}

public sealed class EcgState
{
    public double HeartRate { get; set; } = 60;
    public EcgRhythm Rhythm { get; set; } = EcgRhythm.Sinus;
    /// <summary>Ectopic ventricular beats per minute; also shown as the "PVC" numeric.</summary>
    public int PvcPerMin { get; set; } = 3;
    /// <summary>R-wave amplitude scale, mV (NeoCryBaby monitor_config ecg.amplitude_mv).</summary>
    public double AmplitudeMv { get; set; } = 1.0;
    /// <summary>Top and bottom ECG wave leads as displayed ("I", "II", "III", "aVR", "aVL", "aVF", "V1".."V6").</summary>
    public string TopLead { get; set; } = "I";
    public string BottomLead { get; set; } = "II";
    /// <summary>Pathology id of the recorded rhythm when Rhythm == Recorded (e.g. "ecg00100").</summary>
    public string? RecordedPathology { get; set; }
    public string? RecordedName { get; set; }
    public bool LeadsOff { get; set; }
    /// <summary>CPR artefact superimposed on ECG / pleth / ABP (NeoCryBaby `cpr` message).</summary>
    public bool CprActive { get; set; }
    public double CprRatePerMin { get; set; } = 110;
}

public sealed class Spo2State
{
    public double Spo2 { get; set; } = 98;
    public double PulseRate { get; set; } = 60;
    /// <summary>Perfusion index; scales the pleth amplitude and the perfusion bar.</summary>
    public double PerfusionIndex { get; set; } = 1.0;
    public bool SensorOff { get; set; }
}

public sealed class PressureState
{
    public PressureState(string label, double systolic, double diastolic, double? mean)
    {
        Label = label;
        Systolic = systolic;
        Diastolic = diastolic;
        Mean = mean;
    }

    public string Label { get; set; }
    public double Systolic { get; set; }
    public double Diastolic { get; set; }
    /// <summary>Explicit mean; null means "compute from sys/dia".</summary>
    public double? Mean { get; set; }
    public double MeanOrComputed => Mean ?? Math.Round(Diastolic + (Systolic - Diastolic) / 3.0);
    public bool Zeroed { get; set; } = true;
}

public sealed class VentilationState
{
    // Paw block (cmH2O)
    public double Pip { get; set; } = 20;
    public double Pmean { get; set; } = 20;
    public double Peep { get; set; } = 20;

    // Flow block, row 1 = ventilator settings, row 2 = measured (concept: 15 / 202 / 4.04 and 20 / 202 / 4.04)
    public double RrSet { get; set; } = 15;
    public double TvSet { get; set; } = 202;
    public double MvSet { get; set; } = 4.04;
    public double RrMeasured { get; set; } = 20;
    public double TvMeasured { get; set; } = 202;
    public double MvMeasured { get; set; } = 4.04;

    /// <summary>Respiratory rate that drives the Paw / Flow / CO2 waveforms.</summary>
    public double RespRate { get; set; } = 20;
}

public sealed class Co2State
{
    public double EtCo2 { get; set; } = 38;
    public double AwRr { get; set; } = 20;
    public double ImCo2 { get; set; } = 2;
    public CapnoShape Shape { get; set; } = CapnoShape.Normal;
}

public sealed class CardiacOutputState
{
    public double Cco { get; set; } = 10.0;
    public double Cci { get; set; } = 5.1;
    public double Sv { get; set; } = 167;
    public double Svr { get; set; } = 680;
}

public sealed class NbpState
{
    public double Systolic { get; set; } = 120;
    public double Diastolic { get; set; } = 80;
    public double? Mean { get; set; } = 94;
    public double MeanOrComputed => Mean ?? Math.Round(Diastolic + (Systolic - Diastolic) / 3.0);
    public NbpMode Mode { get; set; } = NbpMode.Auto;
    public int IntervalMinutes { get; set; } = 15;
    /// <summary>Wall-clock time of the last measurement (concept shows 12:30).</summary>
    public DateTime? LastMeasured { get; set; } = DateTime.Today.AddHours(12).AddMinutes(30);
    public bool Measuring { get; set; }
    /// <summary>Cuff pressure while Measuring (mmHg), shown instead of the result.</summary>
    public double CuffPressure { get; set; }
}

public sealed class TemperatureState
{
    public double T1 { get; set; } = 37.2;
    public double T2 { get; set; } = 37.4;
    public string T1Label { get; set; } = "T1";
    public string T2Label { get; set; } = "T2";
    public double DeltaT => Math.Round(Math.Abs(T2 - T1), 1);
}

/// <summary>The "other bed" overview cluster at the bottom left of the concept.</summary>
public sealed class OtherBedState
{
    public string Label { get; set; } = "A-B1";
    public string BedText { get; set; } = "ICU 25/65";
    public double HeartRate { get; set; } = 60;
    public double Spo2 { get; set; } = 98;
    public double NbpSystolic { get; set; } = 120;
    public double NbpDiastolic { get; set; } = 80;
    public double NbpMean { get; set; } = 94;
}

public sealed class AlarmLimit
{
    public AlarmLimit(double low, double high, bool enabled = true)
    {
        Low = low;
        High = high;
        Enabled = enabled;
    }

    public double Low { get; set; }
    public double High { get; set; }
    public bool Enabled { get; set; }
}

public sealed class AlarmLimits
{
    public AlarmLimit Hr { get; } = new(50, 120);
    public AlarmLimit Spo2 { get; } = new(90, 100);
    public AlarmLimit Pulse { get; } = new(50, 120);
    public AlarmLimit AbpSys { get; } = new(90, 160);
    public AlarmLimit AbpDia { get; } = new(50, 90);
    public AlarmLimit AbpMean { get; } = new(70, 110);
    public AlarmLimit Cvp { get; } = new(2, 12);
    public AlarmLimit PapSys { get; } = new(15, 35);
    public AlarmLimit PapDia { get; } = new(4, 16);
    public AlarmLimit PapMean { get; } = new(10, 20);
    public AlarmLimit Pip { get; } = new(5, 40);
    public AlarmLimit EtCo2 { get; } = new(30, 50);
    public AlarmLimit AwRr { get; } = new(8, 30);
    public AlarmLimit ImCo2 { get; } = new(0, 4);
    public AlarmLimit Cco { get; } = new(2, 12);
    public AlarmLimit NbpSys { get; } = new(90, 160);
    public AlarmLimit NbpDia { get; } = new(50, 90);
    public AlarmLimit NbpMean { get; } = new(60, 110);
    public AlarmLimit T1 { get; } = new(36.0, 39.0);
    public AlarmLimit T2 { get; } = new(36.0, 39.0);
    public AlarmLimit Svo2 { get; } = new(60, 90);
    public AlarmLimit Pvc { get; } = new(0, 10);
}

public sealed record ActiveAlarm(
    string Code,
    string Text,
    AlarmPriority Priority,
    /// <summary>Parameter key whose numeric should flash ("hr", "spo2", "abp", ...), or null.</summary>
    string? Parameter,
    DateTime RaisedAt,
    bool Acknowledged = false);

public sealed class MonitorSettings
{
    /// <summary>Sweep speed of ECG / pleth / pressure waves in design pixels per second.
    /// The concept shows HR 60 as one complex per 0.0932 of the screen width (≈100.7 px/s at 1080).</summary>
    public double CardiacSweepPxPerSec { get; set; } = 100.7;
    /// <summary>Sweep speed of Paw / Flow / CO2 waves in design pixels per second (concept ≈ 29.5 px/s).</summary>
    public double RespSweepPxPerSec { get; set; } = 29.5;
    /// <summary>ECG gain multiplier shown as "x1" etc.</summary>
    public double EcgGain { get; set; } = 1.0;
    public bool QrsToneEnabled { get; set; } = true;
    /// <summary>0..10 volume steps (IntelliVue style).</summary>
    public int AlarmVolume { get; set; } = 5;
    public int QrsVolume { get; set; } = 3;
    public bool Frozen { get; set; }
    public bool PrivacyMode { get; set; }
    public bool Standby { get; set; }
    public bool Use24HourClock { get; set; }
    public string LanguageTag { get; set; } = "en";
    /// <summary>Running = live simulation. A controller's `stop` pauses waveforms and alarms.</summary>
    public bool Running { get; set; } = true;

    /// <summary>Active waveform channels in top-to-bottom order ("ecg1", "ecg2", "pleth", "abp", "cvp", "pap", "paw", "flow", "co2").</summary>
    public List<string> ActiveWaves { get; set; } = new()
    {
        "ecg1", "ecg2", "pleth", "abp", "cvp", "pap", "paw", "flow", "co2"
    };

    /// <summary>Active numeric blocks ("hr", "spo2", "abp", "cvp", "pap", "paw", "flow", "co2", "cco", "nbp", "temp").</summary>
    public List<string> ActiveNumerics { get; set; } = new()
    {
        "hr", "spo2", "abp", "cvp", "pap", "paw", "flow", "co2", "cco", "nbp", "temp"
    };

    public bool ShowOtherBed { get; set; } = true;
    public string ActivePresetId { get; set; } = "maternal_std";
}

/// <summary>Network link status shown in the header (wifi icon) and in settings.</summary>
public sealed class LinkStatus
{
    public bool Listening { get; set; }
    public int ConnectedClients { get; set; }
    public string? LastPeer { get; set; }
    public DateTime? LastMessageAt { get; set; }
    public int BatteryPercent { get; set; } = 80;
}

public sealed class MonitorState
{
    public PatientInfo Patient { get; } = new();
    public EcgState Ecg { get; } = new();
    public Spo2State Spo2 { get; } = new();
    public PressureState Abp { get; } = new("ABP", 120, 80, 85);
    public double Cvp { get; set; } = 8.5;
    public PressureState Pap { get; } = new("PAP", 25, 9, 14);
    public VentilationState Ventilation { get; } = new();
    public Co2State Co2 { get; } = new();
    public CardiacOutputState CardiacOutput { get; } = new();
    public NbpState Nbp { get; } = new();
    public TemperatureState Temperature { get; } = new();
    public double Svo2 { get; set; } = 80;
    public OtherBedState OtherBed { get; } = new();
    public AlarmLimits Limits { get; } = new();
    public MonitorSettings Settings { get; } = new();
    public LinkStatus Link { get; } = new();

    /// <summary>Currently active alarms, highest priority first. Owned by the alarm engine.</summary>
    public List<ActiveAlarm> Alarms { get; } = new();
    public AlarmAudioState AlarmAudio { get; set; } = AlarmAudioState.Normal;
    /// <summary>Seconds left on an Audio Pause, when AlarmAudio == Paused.</summary>
    public double AlarmPauseRemaining { get; set; }

    /// <summary>Bumped on every structural change (rhythm, leads, recorded data) so caches can invalidate.</summary>
    public int Revision { get; set; }
}
