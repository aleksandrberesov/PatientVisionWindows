namespace PatientVision.Core.Network;

// PatientVision extensions ("pv-1"): same envelope, snake_case keys, acknowledged only when an id is present.
// Every field is optional; null / missing means "keep the current value".
public abstract partial record TcpMessage
{
    /// <summary>Optional handshake. <c>capabilities</c> containing <c>events</c> subscribes to <see cref="MonitorEventMessage"/> pushes.</summary>
    public sealed record HelloMessage : TcpMessage
    {
        public const string TypeName = "hello";
        public override string Type => TypeName;

        /// <summary>Capability that opts a session in to unsolicited <c>monitor_event</c> frames.</summary>
        public const string EventsCapability = "events";

        public string? Protocol { get; init; }
        public string? App { get; init; }
        public string? Version { get; init; }
        public string? Role { get; init; }
        public IReadOnlyList<string> Capabilities { get; init; } = Array.Empty<string>();

        public bool HasCapability(string capability)
        {
            foreach (var c in Capabilities)
            {
                if (string.Equals(c, capability, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }

    /// <summary>Reply to <see cref="HelloMessage"/>.</summary>
    public sealed record WelcomeMessage : TcpMessage
    {
        public const string TypeName = "welcome";
        public override string Type => TypeName;

        public string? Protocol { get; init; }
        public string? App { get; init; }
        public string? Version { get; init; }
        public IReadOnlyList<string> Capabilities { get; init; } = Array.Empty<string>();
        public IReadOnlyList<int> Ports { get; init; } = Array.Empty<int>();
        public int? Session { get; init; }
    }

    /// <summary>Liveness probe; always answered with <see cref="PongMessage"/>.</summary>
    public sealed record PingMessage : TcpMessage
    {
        public const string TypeName = "ping";
        public override string Type => TypeName;
    }

    /// <summary>Reply to <see cref="PingMessage"/>, carrying the monitor's clock.</summary>
    public sealed record PongMessage : TcpMessage
    {
        public const string TypeName = "pong";
        public override string Type => TypeName;

        public string? Datetime { get; init; }
    }

    /// <summary>Patient header fields (wire object <c>patient{…}</c>).</summary>
    public sealed record PatientInfoMessage : TcpMessage
    {
        public const string TypeName = "patient_info";
        public override string Type => TypeName;

        public string? Name { get; init; }
        public string? Mrn { get; init; }
        public string? Bed { get; init; }
        public string? Unit { get; init; }
        /// <summary><c>adult</c>, <c>pediatric</c> or <c>neonatal</c>.</summary>
        public string? Category { get; init; }
        /// <summary>0 male, 1 female.</summary>
        public int? Gender { get; init; }
        public double? AgeYears { get; init; }
        public double? WeightKg { get; init; }
        public double? HeightCm { get; init; }
    }

    /// <summary>Nested delta over every numeric of the monitor. Absent groups and fields are left unchanged.</summary>
    public sealed record ParametersMessage : TcpMessage
    {
        public const string TypeName = "parameters";
        public override string Type => TypeName;

        public EcgGroup? Ecg { get; init; }
        public Spo2Group? Spo2 { get; init; }
        public PressureGroup? Abp { get; init; }
        public double? Cvp { get; init; }
        public PressureGroup? Pap { get; init; }
        public PawGroup? Paw { get; init; }
        public FlowGroup? Flow { get; init; }
        /// <summary>Respiration rate that drives the Paw / Flow / CO2 waveforms.</summary>
        public double? RespRate { get; init; }
        public Co2Group? Co2 { get; init; }
        public CcoGroup? Cco { get; init; }
        public PressureGroup? Nbp { get; init; }
        public TempGroup? Temp { get; init; }
        public double? Svo2 { get; init; }
        public OtherBedGroup? OtherBed { get; init; }

        /// <summary><c>ecg{hr, rhythm, pathology, pvc_per_min, amplitude_mv, top_lead, bottom_lead, leads_off}</c>.</summary>
        public sealed record EcgGroup
        {
            public double? Hr { get; init; }
            /// <summary>Wire rhythm name (see <see cref="WireNames.Rhythm"/>).</summary>
            public string? Rhythm { get; init; }
            /// <summary>Recorded rhythm id to play when <see cref="Rhythm"/> is <c>recorded</c>.</summary>
            public string? Pathology { get; init; }
            public int? PvcPerMin { get; init; }
            public double? AmplitudeMv { get; init; }
            public string? TopLead { get; init; }
            public string? BottomLead { get; init; }
            public bool? LeadsOff { get; init; }
        }

        /// <summary><c>spo2{value, pulse, perf, sensor_off}</c>.</summary>
        public sealed record Spo2Group
        {
            public double? Value { get; init; }
            public double? Pulse { get; init; }
            public double? Perf { get; init; }
            public bool? SensorOff { get; init; }
        }

        /// <summary><c>{sys, dia, mean}</c> for abp / pap / nbp.</summary>
        public sealed record PressureGroup
        {
            public double? Sys { get; init; }
            public double? Dia { get; init; }
            public double? Mean { get; init; }
        }

        /// <summary><c>paw{pip, pmean, peep}</c>, cmH2O.</summary>
        public sealed record PawGroup
        {
            public double? Pip { get; init; }
            public double? Pmean { get; init; }
            public double? Peep { get; init; }
        }

        /// <summary><c>flow{rr_set, tv_set, mv_set, rr, tv, mv}</c>.</summary>
        public sealed record FlowGroup
        {
            public double? RrSet { get; init; }
            public double? TvSet { get; init; }
            public double? MvSet { get; init; }
            public double? Rr { get; init; }
            public double? Tv { get; init; }
            public double? Mv { get; init; }
        }

        /// <summary><c>co2{et, awrr, im, shape}</c>; shape is 0 normal, 1 shark fin, 2 irregular (or the name).</summary>
        public sealed record Co2Group
        {
            public double? Et { get; init; }
            public double? AwRr { get; init; }
            public double? Im { get; init; }
            public int? Shape { get; init; }
        }

        /// <summary><c>cco{cco, cci, sv, svr}</c>.</summary>
        public sealed record CcoGroup
        {
            public double? Cco { get; init; }
            public double? Cci { get; init; }
            public double? Sv { get; init; }
            public double? Svr { get; init; }
        }

        /// <summary><c>temp{t1, t2}</c>, °C.</summary>
        public sealed record TempGroup
        {
            public double? T1 { get; init; }
            public double? T2 { get; init; }
        }

        /// <summary><c>other_bed{label, bed, hr, spo2, nbp_sys, nbp_dia, nbp_mean}</c>.</summary>
        public sealed record OtherBedGroup
        {
            public string? Label { get; init; }
            public string? Bed { get; init; }
            public double? Hr { get; init; }
            public double? Spo2 { get; init; }
            public double? NbpSys { get; init; }
            public double? NbpDia { get; init; }
            public double? NbpMean { get; init; }
        }
    }

    /// <summary>Alarm limits per parameter key (<c>hr</c>, <c>spo2</c>, <c>abp_sys</c>, …; see the protocol doc).</summary>
    public sealed record AlarmLimitsMessage : TcpMessage
    {
        public const string TypeName = "alarm_limits";
        public override string Type => TypeName;

        public IReadOnlyDictionary<string, LimitDelta> Limits { get; init; } = EmptyLimits;

        private static readonly IReadOnlyDictionary<string, LimitDelta> EmptyLimits = new Dictionary<string, LimitDelta>();
    }

    /// <summary>One <c>alarm_limits</c> entry: <c>{low, high, enabled}</c>, each optional.</summary>
    public sealed record LimitDelta(double? Low, double? High, bool? Enabled);

    /// <summary>
    /// Forces a custom alarm on (<see cref="Active"/> true) or clears it. A clear without <see cref="AlarmId"/> and
    /// <see cref="Code"/> clears every forced alarm.
    /// </summary>
    public sealed record AlarmMessage : TcpMessage
    {
        public const string TypeName = "alarm";
        public override string Type => TypeName;

        public string? AlarmId { get; init; }
        public string? Code { get; init; }
        public string? Text { get; init; }
        /// <summary><c>high</c> (red), <c>medium</c> (yellow) or <c>inop</c> (cyan).</summary>
        public string? Priority { get; init; }
        /// <summary>Parameter whose numeric flashes (<c>hr</c>, <c>spo2</c>, <c>abp</c>, …).</summary>
        public string? Parameter { get; init; }
        public bool Active { get; init; } = true;
    }

    /// <summary>NIBP control: <c>command</c> = measure | stop | auto | manual | stat, optional <c>interval_min</c>.</summary>
    public sealed record NibpMessage : TcpMessage
    {
        public const string TypeName = "nibp";
        public override string Type => TypeName;

        public string? Command { get; init; }
        public int? IntervalMin { get; init; }
    }

    /// <summary>Display and audio settings.</summary>
    public sealed record MonitorSettingsMessage : TcpMessage
    {
        public const string TypeName = "monitor_settings";
        public override string Type => TypeName;

        /// <summary>ECG / pleth / pressure sweep, mm/s (6.25, 12.5, 25, 50).</summary>
        public double? SweepMmS { get; init; }
        /// <summary>Paw / Flow / CO2 sweep, mm/s (3.125 … 25).</summary>
        public double? RespSweepMmS { get; init; }
        /// <summary>Raw cardiac sweep in design pixels per second (overrides <see cref="SweepMmS"/>).</summary>
        public double? CardiacSweepPxS { get; init; }
        /// <summary>Raw respiratory sweep in design pixels per second (overrides <see cref="RespSweepMmS"/>).</summary>
        public double? RespSweepPxS { get; init; }
        public string? TopLead { get; init; }
        public string? BottomLead { get; init; }
        public double? EcgGain { get; init; }
        public bool? QrsTone { get; init; }
        public int? AlarmVolume { get; init; }
        public int? QrsVolume { get; init; }
        public bool? Frozen { get; init; }
        public bool? Privacy { get; init; }
        public bool? Standby { get; init; }
        public string? Language { get; init; }
        public bool? Clock24h { get; init; }
    }

    /// <summary>Status poll; answered with <see cref="MonitorStatusMessage"/> carrying the same id.</summary>
    public sealed record MonitorStatusRequest : TcpMessage
    {
        public const string TypeName = "monitor_status_request";
        public override string Type => TypeName;
    }

    /// <summary>Snapshot of what the monitor shows (reply to <see cref="MonitorStatusRequest"/>).</summary>
    public sealed record MonitorStatusMessage : TcpMessage
    {
        public const string TypeName = "monitor_status";
        public override string Type => TypeName;

        public bool Running { get; init; }
        public double? Hr { get; init; }
        public double? Spo2 { get; init; }
        public string? Rhythm { get; init; }
        public string? RecordedPathology { get; init; }
        public IReadOnlyList<AlarmInfo> Alarms { get; init; } = Array.Empty<AlarmInfo>();
        /// <summary><c>normal</c>, <c>paused</c> or <c>off</c>.</summary>
        public string? Audio { get; init; }
        public bool Silenced { get; init; }
        public bool NbpBusy { get; init; }
        public int? Battery { get; init; }
        public bool Frozen { get; init; }
        public bool Standby { get; init; }
        public int? Clients { get; init; }
    }

    /// <summary>One active alarm inside <see cref="MonitorStatusMessage.Alarms"/>.</summary>
    public sealed record AlarmInfo(string Code, string Text, string Priority, string? Parameter, bool Acknowledged);

    /// <summary>
    /// Unsolicited event pushed only to sessions that said <c>hello</c> with the <c>events</c> capability. It never
    /// carries a <c>status</c> key, so it can never be mistaken for a CardioSimulator verdict.
    /// </summary>
    public sealed record MonitorEventMessage : TcpMessage
    {
        public const string TypeName = "monitor_event";
        public override string Type => TypeName;

        /// <summary>e.g. <c>alarm_raised</c>, <c>alarm_cleared</c>, <c>alarm_silenced</c>, <c>nibp_result</c>, <c>user_action</c>.</summary>
        public required string Kind { get; init; }
        public string? Code { get; init; }
        public string? Text { get; init; }
        public string? Priority { get; init; }
        public string? Parameter { get; init; }
        public double? Value { get; init; }
        public string? Datetime { get; init; }
    }
}
