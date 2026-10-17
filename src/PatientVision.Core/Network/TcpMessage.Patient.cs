namespace PatientVision.Core.Network;

// NeoCryBaby patient-state dialect (NeoCryBaby\docs\tcp_protocol.md). Every numeric field is nullable:
// PatientVision merges whatever arrives ("missing" and null both mean "keep").
public abstract partial record TcpMessage
{
    /// <summary>Bedside snapshot: <c>heart.rate</c>, <c>breath.rate</c>, <c>pressure[sys,dia]</c>, <c>spo2</c>, <c>etco2</c>, <c>t_body</c>.</summary>
    public sealed record VitalsMessage : TcpMessage
    {
        public const string TypeName = "vitals";
        public override string Type => TypeName;

        public long? ElapsedMs { get; init; }
        public double? HeartRate { get; init; }
        public double? RespRate { get; init; }
        /// <summary><c>full</c>, <c>left</c>, <c>right</c> or <c>seesaw</c>.</summary>
        public string? BreathType { get; init; }
        public double? BpSystolic { get; init; }
        public double? BpDiastolic { get; init; }
        public double? Spo2 { get; init; }
        public double? EtCo2 { get; init; }
        public double? TempBody { get; init; }
        public double? Spo2Pre { get; init; }
        public double? Spo2Post { get; init; }
    }

    /// <summary>CPR telemetry, re-sent with every vitals push while compressions run (wire key <c>cpr{…}</c>).</summary>
    public sealed record CprMessage : TcpMessage
    {
        public const string TypeName = "cpr";
        public override string Type => TypeName;

        public bool Active { get; init; } = true;
        public double? RatePerMin { get; init; }
        public double? DepthCm { get; init; }
        public double? ReleaseDepthCm { get; init; }
        public int? CycleCount { get; init; }
        public string? Ratio { get; init; }
    }

    /// <summary>One intervention-log entry from the instructor app.</summary>
    public sealed record EventMessage : TcpMessage
    {
        public const string TypeName = "event";
        public override string Type => TypeName;

        public required string Category { get; init; }
        public required string Message { get; init; }
        public long? OffsetMs { get; init; }
        public double? Value { get; init; }
        public string? Tag { get; init; }
    }

    /// <summary>Waveform shape settings: <c>ecg.amplitude_mv</c>, <c>pleth.perfusion_index</c>, <c>capno.waveform_shape</c>, <c>resp.*</c>.</summary>
    public sealed record MonitorConfigMessage : TcpMessage
    {
        public const string TypeName = "monitor_config";
        public override string Type => TypeName;

        public double? EcgAmplitudeMv { get; init; }
        public double? PerfusionIndex { get; init; }
        /// <summary>0 rectangular (normal), 1 shark fin, 2 irregular.</summary>
        public int? CapnoWaveformShape { get; init; }
        /// <summary>0 irregular, 1 periodic, 2 apnea gaps.</summary>
        public int? RespWaveformType { get; init; }
        public double? RespTidalVolumeEst { get; init; }
    }

    /// <summary>
    /// Clinical-state delta. Only the fields a monitor shows are modelled; the decoder ignores the rest
    /// (labs, pupils, clinical signs, …).
    /// </summary>
    public sealed record ClinicalStateMessage : TcpMessage
    {
        public const string TypeName = "clinical_state";
        public override string Type => TypeName;

        /// <summary><c>patient_data.age</c> in HOURS (neonatal convention).</summary>
        public double? AgeHours { get; init; }
        public double? WeightKg { get; init; }
        public double? HeightCm { get; init; }
        /// <summary>0 male, 1 female.</summary>
        public int? Gender { get; init; }
        public double? Cvp { get; init; }
        /// <summary>Wire key <c>CO</c> (uppercase), L/min.</summary>
        public double? CardiacOutput { get; init; }
        public double? Icp { get; init; }
        public double? Peep { get; init; }
        public double? TidalVolume { get; init; }
        public double? FiO2 { get; init; }
    }

    /// <summary>Battery poll; answered with <see cref="BatteryMessage"/> carrying the same id.</summary>
    public sealed record BatteryRequestCommand : TcpMessage
    {
        public const string TypeName = "battery_request";
        public override string Type => TypeName;
    }

    /// <summary>Reply to <see cref="BatteryRequestCommand"/>.</summary>
    public sealed record BatteryMessage : TcpMessage
    {
        public const string TypeName = "battery";
        public override string Type => TypeName;

        public double Percent { get; init; }
    }

    /// <summary>Sensor poll; answered with <see cref="SensorsMessage"/> (PatientVision has no sensors: empty values).</summary>
    public sealed record SensorsRequestCommand : TcpMessage
    {
        public const string TypeName = "sensors_request";
        public override string Type => TypeName;

        public IReadOnlyList<string> Sensors { get; init; } = Array.Empty<string>();
    }

    /// <summary>Reply to <see cref="SensorsRequestCommand"/>.</summary>
    public sealed record SensorsMessage : TcpMessage
    {
        public const string TypeName = "sensors";
        public override string Type => TypeName;

        public IReadOnlyDictionary<string, double> Values { get; init; } = EmptyValues;

        private static readonly IReadOnlyDictionary<string, double> EmptyValues = new Dictionary<string, double>();
    }
}
