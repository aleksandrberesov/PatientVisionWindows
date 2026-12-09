namespace PatientVision.App.Rendering;

/// <summary>
/// Every position and size of the monitor screen in the 1080 x 1840 design space. Values are the
/// concept fractions (fx = x / 1080, fy = y / 1840, docs\research\concept-spec.md) converted to
/// design px and tuned against Concept\concept_rectified.png. Text is placed by baseline;
/// "ink" anchors use the glyph outline box. Mirrored 1:1 in docs\spec\visual-spec.md.
/// </summary>
public static class MonitorLayout
{
    public const float W = 1080f;
    public const float H = 1840f;

    public static float X(double fx) => (float)(fx * W);
    public static float Y(double fy) => (float)(fy * H);

    // ============================================================================ header (B)
    public static readonly Box Header = Box.F(0, 0, 1, 0.0425);
    public const float HeaderEdgeHeight = 4f;

    /// <summary>Patient-category person icon (head + body) and the pill under it.</summary>
    public static readonly Box PersonIcon = new(11f, 9f, 40f, 51f);
    public static readonly Box CategoryPill = new(8f, 56f, 46f, 72f);
    public static readonly TextStyle CategoryPillText = new(11.5f, FontWeightKind.Medium, 0.82f);

    public static readonly float StatusX = 51f;
    public const float StatusBaseline = 32f;
    public static readonly float StatusMaxWidth = X(0.30);
    public static readonly TextStyle StatusText = new(21f, FontWeightKind.Regular, 0.84f);

    public static readonly float BedX = 51f;
    public const float BedBaseline = 70f;
    public static readonly TextStyle BedText = new(28f, FontWeightKind.Regular, 0.80f);

    public static readonly float NameX = X(0.226);
    public const float NameBaseline = 70f;
    public static readonly float NameMaxWidth = X(0.33 - 0.223) + 60f;
    public static readonly TextStyle NameText = new(27f, FontWeightKind.Regular, 0.80f);

    /// <summary>Centre area for the top alarm message (fx 0.35–0.78).</summary>
    public static readonly Box AlarmBox = Box.F(0.345, 0.006, 0.775, 0.037);
    public static readonly TextStyle AlarmText = new(30f, FontWeightKind.Medium, 0.86f);
    public static readonly TextStyle AlarmCountText = new(20f, FontWeightKind.Medium, 0.86f);
    public const float AlarmCountWidth = 44f;

    /// <summary>Audio paused / off indicator: bell icon then countdown, left of the wifi icon.</summary>
    public static readonly Box AudioBell = Box.F(0.792, 0.004, 0.814, 0.020);
    public static readonly float AudioCountdownX = X(0.820);
    public const float AudioCountdownBaseline = 30f;
    public static readonly TextStyle AudioCountdownText = TextStyle.Numeric(26f);

    public static readonly Box Wifi = Box.F(0.919, 0.004, 0.941, 0.018);
    public static readonly Box Battery = Box.F(0.956, 0.005, 0.995, 0.0165);

    public static readonly float ClockRight = X(0.995);
    public const float ClockBaseline = 72f;
    public static readonly TextStyle ClockDigits = TextStyle.Numeric(38f);
    public static readonly TextStyle ClockAmPm = new(22f, FontWeightKind.Medium, 0.84f);
    public const float ClockAmPmGap = 5f;

    // ============================================================================ waves (C)
    public static readonly float WaveAreaRight = X(0.655);
    public static readonly float TraceX0 = X(0.016);
    public static readonly float TraceX1 = X(0.653);
    public static int TraceColumns => (int)MathF.Round(TraceX1 - TraceX0);
    public const int EraseGapColumns = 10;
    public const float TraceWidth = 2.8f;
    public const float EcgTraceWidth = 2.6f;
    /// <summary>Dashed flat line of a row without signal (leads off / sensor off).</summary>
    public const float FlatLineWidth = 2f;

    /// <summary>Row boundaries (fy): ECG I, ECG II, Pleth, ABP, CVP, PAP, Paw, Flow, CO2.</summary>
    public static readonly float[] RowEdges =
    {
        Y(0.0425), Y(0.1247), Y(0.2042), Y(0.2821), Y(0.3611), Y(0.4395), Y(0.5185), Y(0.5975), Y(0.6759), Y(0.7544),
    };

    public static Box Row(int index) => new(0f, RowEdges[index], WaveAreaRight, RowEdges[index + 1]);

    public static readonly float WaveLabelX = X(0.008);
    /// <summary>Label baseline below the row top (ECG I sits lower under the header fade).</summary>
    public const float WaveLabelBaselineEcg1 = 28f;
    public const float WaveLabelBaseline = 24f;
    public static readonly TextStyle WaveLabel = new(20f, FontWeightKind.Medium, 0.86f);
    public static readonly TextStyle Co2WaveLabel = new(17f, FontWeightKind.Medium, 0.86f);

    /// <summary>Scale numbers: right edge, top one level with the label, bottom one near the row bottom.</summary>
    public static readonly float ScaleRight = X(0.081);
    public const float ScaleBottomBaselineFromBottom = 12f;
    public static readonly TextStyle WaveScale = new(15f, FontWeightKind.Regular, 0.86f);

    /// <summary>ECG header row: gain token, filter words, status bar.</summary>
    public static readonly float EcgGainX = X(0.116);
    public static readonly float EcgFilterX = X(0.157);
    public static readonly float EcgNotchX = X(0.221);
    public static readonly TextStyle EcgStatusText = new(18f, FontWeightKind.Medium, 0.86f);
    public static readonly Box EcgStatusBar1 = new(X(0.338), 86f, X(0.653), 110f);
    public static readonly Box EcgStatusBar2 = new(X(0.338), 231f, X(0.653), 255f);

    /// <summary>"1 mV" calibration mark under the first complex: a thin vertical bar hanging from the
    /// ECG baseline (length as a fraction of the row height) and its tag (baselines relative to the row top).</summary>
    public const float CalBarX = 65f;
    public const float CalBarLengthRel = 0.15f;
    public const float CalBarWidth = 1.6f;
    public const float CalTagX = 74f;
    public const float CalTagBaselineEcg1 = 113f;
    public const float CalTagBaselineEcg2 = 106f;
    public static readonly TextStyle CalTag = new(14f, FontWeightKind.Regular, 0.86f);

    /// <summary>CO2 inverse-video label box.</summary>
    public static readonly Box Co2LabelBox = new(8f, 1249f, 47f, 1269f);

    /// <summary>
    /// Wave value → y of every row (ECG I, ECG II, Pleth, ABP, CVP, PAP, Paw, Flow, CO2): two
    /// calibration points (value, fraction of the row height from the row top), linear in between,
    /// clamped 2 px inside the row. Calibrated so the engine's default state lands where the concept
    /// draws each wave; the scale numbers are the two calibration values (ECG rows show none).
    /// ECG: 1 mV (x1 gain) = 0.22 of the row; values are multiplied by the gain first.
    /// </summary>
    public static readonly WaveScale[] WaveScales =
    {
        new(1f, 0.406f, 0f, 0.626f, null, null),
        new(1f, 0.397f, 0f, 0.617f, null, null),
        new(1f, 0.316f, 0f, 0.809f, null, null),
        new(140f, 0.109f, 60f, 0.909f, "140", "60"),
        new(15f, 0.214f, 0f, 0.894f, "15", "0"),
        new(35f, 0.155f, 5f, 0.881f, "35", "5"),
        new(40f, 0.047f, 0f, 0.814f, "40", "0"),
        new(60f, 0.120f, -60f, 0.855f, "60", "-60"),
        new(40f, 0.228f, 0f, 0.916f, "40", "0"),
    };

    /// <summary>
    /// ABP auto scale: the scale numbers are the systolic + margin rounded up and the diastolic -
    /// margin rounded down to a step (120/80 -> 140/60), drawn at the row's calibration fractions,
    /// so the default pressure lands where the concept draws it and other pressures never clip.
    /// </summary>
    public const float AbpScaleStep = 20f;
    public const float AbpScaleMargin = 10f;

    // ============================================================================ separators (A)
    public static readonly float WaveSepX0 = X(0.010);
    public static readonly float WaveSepX1 = X(0.650);
    public static readonly float NumSepX0 = X(0.672);
    public static readonly float NumSepX1 = X(0.995);
    public const float SeparatorWidth = 1.5f;
    public static readonly Box AccentLine = new(X(0.844), Y(0.8320) - 1f, X(0.995), Y(0.8320) + 1f);

    // ============================================================================ numerics (D)
    public static readonly Box NumericsColumn = Box.F(0.668, 0.0425, 1.0, 0.9210);
    public static readonly float NumLabelX = X(0.672);
    public static readonly float LimitRight = X(0.718);
    public static readonly float ValueX = X(0.768);
    public static readonly float NumRight = X(0.995);

    public static readonly TextStyle BlockLabel = new(19f, FontWeightKind.Medium, 0.86f);
    public static readonly TextStyle BlockUnit = new(12f, FontWeightKind.Regular, 0.86f);
    public static readonly TextStyle Limit = new(17f, FontWeightKind.Regular, 0.86f);
    public const float LabelBaselineFromTop = 17f;
    public const float UnitBaselineFromTop = 33f;
    public const float LimitLineGap = 22f;

    public static readonly Box HrBlock = Box.F(0.668, 0.0425, 1, 0.2042);
    public static readonly Box Spo2Block = Box.F(0.668, 0.2042, 1, 0.2821);
    public static readonly Box AbpBlock = Box.F(0.668, 0.2821, 1, 0.3611);
    public static readonly Box CvpBlock = Box.F(0.668, 0.3611, 1, 0.4395);
    public static readonly Box PapBlock = Box.F(0.668, 0.4395, 1, 0.5185);
    public static readonly Box PawBlock = Box.F(0.668, 0.5185, 1, 0.5975);
    public static readonly Box FlowBlock = Box.F(0.668, 0.5975, 1, 0.6759);
    public static readonly Box Co2Block = Box.F(0.668, 0.6759, 1, 0.7544);
    public static readonly Box CcoBlock = Box.F(0.668, 0.7544, 1, 0.8333);
    public static readonly Box NbpBlock = Box.F(0.668, 0.8333, 1, 0.9210);
    public static readonly Box TempBlock = Box.F(0, 0.8333, 0.333, 0.9210);
    public static readonly Box Svo2Block = Box.F(0.333, 0.8333, 0.668, 0.9210);

    // HR
    public const float HrLabelBaseline = 106f;
    public const float HrUnitBaseline = 122f;
    public static readonly TextStyle HrValue = TextStyle.Numeric(224f, 0.81f, -0.034f);
    public static readonly float HrValueX = X(0.770);
    public const float HrValueBaseline = 304f;
    public const float HrLimitBaseline = 306f;
    public static readonly float PvcLabelRight = X(0.794);
    public static readonly float PvcValueX = X(0.807);
    public const float PvcBaseline = 362f;
    public static readonly TextStyle PvcLabel = new(17f, FontWeightKind.Regular, 0.86f);
    public static readonly TextStyle PvcValue = TextStyle.Numeric(53f);

    // SpO2
    public static readonly TextStyle Spo2Value = TextStyle.Numeric(118f);
    public const float Spo2ValueBaseline = 505f;
    public const float Spo2LimitBaseline = 507f;
    public static readonly Box PerfusionBar = new(X(0.894), 432f, X(0.907), 509f);
    public static readonly float PerfTickX = X(0.912);
    public static readonly TextStyle PerfTick = new(12f, FontWeightKind.Regular, 0.86f);
    public static readonly float PulseX = 1026f;
    public const float PulseBaseline = 464f;
    public static readonly TextStyle PulseValue = TextStyle.Numeric(38f, 0.85f);
    public static readonly float PerfValueX = 1028f;
    public const float PerfValueBaseline = 508f;
    public static readonly TextStyle PerfValue = TextStyle.Numeric(27f, 0.86f);

    // ABP
    public static readonly TextStyle AbpValue = TextStyle.Numeric(80f, 0.785f);
    public static readonly float AbpValueX = 831f;
    public const float AbpValueBaseline = 606f;
    public const float AbpLimitBaseline = 607f;
    public static readonly float AbpMeanRight = 1011f;
    public const float AbpMeanBaseline = 642f;
    public static readonly TextStyle MeanValue = TextStyle.Numeric(35f, MonitorFonts.MeanCondense);
    public static readonly float SideLimitsRight = X(0.979);
    public static readonly TextStyle SideLimit = new(15f, FontWeightKind.Regular, 0.86f);
    public static readonly float[] AbpSideBaselines = { 580f, 603f, 627f, 650f };

    // CVP
    public static readonly TextStyle CvpValue = TextStyle.Numeric(128f, 0.75f);
    public const float CvpValueBaseline = 796f;
    public const float CvpLimitBaseline = 796f;

    // PAP
    public static readonly TextStyle PapValue = TextStyle.Numeric(80f);
    public static readonly float PapSysX = X(0.7715);
    public static readonly float PapDiaX = X(0.854);
    public const float PapValueBaseline = 894f;
    public const float PapLimitBaseline = 893f;
    public static readonly float PapMeanX = 941f;
    public const float PapMeanBaseline = 931f;
    public static readonly TextStyle PapMean = TextStyle.Numeric(32f, MonitorFonts.MeanCondense);
    public static readonly float PapHeadSysX = X(0.767);
    public static readonly float PapHeadDiaX = X(0.845);
    public const float PapHeadBaseline = 830f;
    public static readonly TextStyle ColumnHeading = new(15f, FontWeightKind.Regular, 0.86f);
    public static readonly float[] PapSideBaselines = { 871f, 893f, 916f, 938f };

    // Paw
    public static readonly TextStyle PawValue = TextStyle.Numeric(62f, 0.83f);
    public static readonly TextStyle Prefix = new(14f, FontWeightKind.Regular, 0.86f);
    public static readonly float PawAX = X(0.765);
    public static readonly float PawBX = 969f;
    public const float PawRow1Baseline = 1025f;
    public const float PawRow2Baseline = 1084f;
    public const float PrefixGap = 6f;

    // Flow
    public static readonly TextStyle FlowValue = TextStyle.Numeric(42f);
    public static readonly float[] FlowValueX = { X(0.770), X(0.851), X(0.940) };
    public static readonly float[] FlowPrefixRight = { X(0.748), X(0.833), X(0.928) };
    public const float FlowRow1Baseline = 1177f;
    public const float FlowRow2Baseline = 1231f;
    /// <summary>Flow prefixes sit a little above the value baseline (centred on the lower half of the digits).</summary>
    public const float FlowPrefixRaise = 6f;

    // CO2
    public static readonly TextStyle Co2Value = TextStyle.Numeric(160f, 0.765f);
    public static readonly float Co2ValueX = X(0.767);
    public const float Co2ValueBaseline = 1374f;
    public const float Co2LimitBaseline = 1373f;
    public const float Co2LabelBaseline = 1264f;
    public const float Co2UnitBaseline = 1281f;
    public static readonly float Co2SubLabelRight = X(0.943);
    public static readonly float Co2SubValueX = X(0.947);
    public const float AwRrBaseline = 1333f;
    public const float ImCo2Baseline = 1378f;
    public static readonly TextStyle Co2SubValue = TextStyle.Numeric(46f);
    public static readonly TextStyle Co2SubLabel = new(14f, FontWeightKind.Regular, 0.86f);

    // CCO
    public static readonly TextStyle CcoValue = TextStyle.Numeric(102f, 0.83f, -0.075f);
    public static readonly float CcoValueX = X(0.765);
    public const float CcoValueBaseline = 1518f;
    public const float CcoLimitBaseline = 1518f;
    public static readonly float CcoTableLabelX = X(0.900);
    public static readonly float CcoTableValueRight = X(0.990);
    public static readonly float[] CcoTableBaselines = { 1469f, 1491f, 1513f };
    public static readonly TextStyle CcoTable = new(17f, FontWeightKind.Regular, 0.86f);

    // NBP
    public static readonly TextStyle NbpValue = TextStyle.Numeric(70f, 0.82f);
    public static readonly float NbpValueX = X(0.773);
    public const float NbpValueBaseline = 1616f;
    public const float NbpLimitBaseline = 1617f;
    public static readonly float NbpMeanX = 942f;
    public const float NbpMeanBaseline = 1659f;
    public static readonly TextStyle NbpMean = TextStyle.Numeric(32f, MonitorFonts.MeanCondense);
    public static readonly float NbpHeadModeX = X(0.762);
    public static readonly float NbpHeadIntervalX = X(0.884);
    public static readonly float NbpHeadTimeRight = X(0.995);
    public const float NbpHeadBaseline = 1555f;
    public static readonly float[] NbpSideBaselines = { 1597f, 1617f, 1645f, 1665f };
    public static readonly float NbpSideRight = X(0.972);
    public const float NbpMeasuringBaseline = 1578f;

    // ============================================================================ bottom (E)
    public static readonly Box NavyPanel = Box.F(0, 0.7544, 0.333, 0.9210);
    public static readonly Box NavyStrip = Box.F(0, 0.7544, 0.088, 0.8333);
    public static readonly float BottomSepY = Y(0.8333);

    // Other bed
    public static readonly float ObLabelX = X(0.014);
    public const float ObLabelBaseline = 1410f;
    public static readonly TextStyle ObLabel = new(18f, FontWeightKind.Medium, 0.86f);
    public static readonly Box ObBar = Box.F(0.094, 0.7555, 0.326, 0.7712);
    public static readonly float ObBarTextX = X(0.108);
    public const float ObBarTextBaseline = 1412f;
    public static readonly TextStyle ObBarText = new(18f, FontWeightKind.Medium, 0.86f);
    public static readonly Box ObGearTile = Box.F(0.016, 0.773, 0.081, 0.812);
    public static readonly float ObParamLabelX = X(0.100);
    public static readonly float ObValueX = X(0.150);
    public const float ObHrBaseline = 1471f;
    public const float ObSpo2Baseline = 1526f;
    public static readonly TextStyle ObParamLabel = new(16f, FontWeightKind.Medium, 0.86f);
    public static readonly TextStyle ObHrValue = TextStyle.Numeric(69f, 0.77f);
    public static readonly TextStyle ObSpo2Value = TextStyle.Numeric(68f);
    public const float ObHrLabelBaseline = 1440f;
    public const float ObSpo2LabelBaseline = 1497f;
    public static readonly float ObNbpLabelX = X(0.212);
    public const float ObNbpLabelBaseline = 1437f;
    public static readonly float ObNbpValueX = 239f;
    public const float ObNbpValueBaseline = 1493f;
    public static readonly TextStyle ObNbpValue = TextStyle.Numeric(59.5f, 0.66f);
    public static readonly float ObNbpMeanX = 309f;
    public const float ObNbpMeanBaseline = 1513f;
    public static readonly TextStyle ObNbpMean = TextStyle.Numeric(20f, 0.95f);

    // Temp
    public static readonly float TempLabelX = X(0.012);
    public const float TempLabelBaseline = 1554f;
    public const float TempUnitBaseline = 1571f;
    public static readonly float TempLimitRight = X(0.050);
    public static readonly float TempTagX = X(0.058);
    public static readonly float TempValueX = X(0.100);
    public const float T1Baseline = 1613f;
    public const float T2Baseline = 1666f;
    public static readonly TextStyle TempValue = TextStyle.Numeric(62f, 0.645f);
    public static readonly TextStyle TempTag = new(16f, FontWeightKind.Medium, 0.86f);
    public static readonly TextStyle TempLimit = new(14f, FontWeightKind.Regular, 0.86f);
    public static readonly float DeltaLabelX = X(0.240);
    public static readonly float DeltaValueX = X(0.278);
    public const float DeltaBaseline = 1665f;
    public static readonly TextStyle DeltaValue = TextStyle.Numeric(40f, 0.72f);

    // SvO2
    public static readonly float Svo2LabelX = X(0.344);
    public const float Svo2LabelBaseline = 1556f;
    public static readonly float Svo2LimitRight = X(0.381);
    public const float Svo2LimitBaseline = 1662f;
    public static readonly float Svo2ValueX = 468f;
    public const float Svo2ValueBaseline = 1664f;
    public static readonly TextStyle Svo2Value = TextStyle.Numeric(119f, 0.81f);
    public static readonly TextStyle Svo2Percent = new(18f, FontWeightKind.Regular, 0.86f);
    public static readonly float Svo2PercentX = X(0.574);
    public const float Svo2PercentBaseline = 1660f;
    public static readonly Box Svo2Bars = Box.F(0.613, 0.8720, 0.651, 0.9040);
    public const int Svo2BarSegments = 5;

    // ============================================================================ SmartKeys (E)
    public static readonly Box SmartKeyArea = new(0f, Y(0.9165), W, H);
    /// <summary>Horizontal edges (fx) of the left tall key, center rows, and right tall key; tiles are inset by half the gap.</summary>
    public static readonly float KeyLeftEdge = X(0.0045);
    public static readonly float KeyCenterLeft = X(0.0833);
    public static readonly float KeyCenterRight = X(0.9167);
    public static readonly float KeyRightEdge = X(0.9975);
    public static readonly float KeyRow1Top = Y(0.9178);
    public static readonly float KeyRowSplit = Y(0.9591);
    public static readonly float KeyRow2Bottom = Y(0.9989);
    public const float KeyGap = 5f;
    public const float KeyRadius = 5f;
    public const float KeyIconCenterRel = 0.30f;
    public const float KeyLabelBaselineRel = 0.77f;
    /// <summary>Lower-row icon and label sit lower in their tile (the concept's bottom row runs under the bezel).</summary>
    public const float KeyRow2Drop = 6f;
    public const float TallKeyIconCenterRel = 0.452f;
    public const float TallKeyLabelBaselineRel = 0.785f;
    public static readonly TextStyle KeyLabel = new(16.5f, FontWeightKind.Medium, 0.80f);
    public const float KeyIconSize = 32f;
    public const float TallKeyIconSize = 40f;

    // ============================================================================ states
    public static readonly Box FrozenLabel = new(X(0.522), 87f, X(0.648), 109f);
    public static readonly TextStyle FrozenText = new(19f, FontWeightKind.Medium, 0.86f);
    public static readonly TextStyle PrivacyText = new(64f, FontWeightKind.Regular, 0.86f);
    public static readonly TextStyle StandbyTitle = new(96f, FontWeightKind.Regular, 0.86f);
    public static readonly TextStyle StandbyName = new(44f, FontWeightKind.Regular, 0.86f);
    public const float StandbyTitleBaseline = 773f;
    public const float StandbyNameBaseline = 853f;
    public const float StandbyBedBaseline = 913f;
    /// <summary>Privacy message: centred horizontally and in the space below the header.</summary>
    public static readonly float PrivacyBaseline = (Header.Y1 + H) * 0.5f + 64f * MonitorFonts.CapHeight * 0.5f;
    public static readonly TextStyle MeasuringText = new(16f, FontWeightKind.Medium, 0.86f);
    public const float AlarmHighlightPad = 6f;
}

/// <summary>Linear value → y calibration of a wave row (see <see cref="MonitorLayout.WaveScales"/>).</summary>
public readonly record struct WaveScale(float TopValue, float TopRel, float BottomValue, float BottomRel,
    string? TopText, string? BottomText);
