using PatientVision.Core.Domain;

namespace PatientVision.Core.Network;

/// <summary>
/// Wire vocabulary ↔ domain enums. All parsers ignore case and surrounding whitespace and return null for an
/// unknown name, so a newer peer's value never breaks an older monitor.
/// </summary>
public static class WireNames
{
    /// <summary>Synthetic pathology ids CardioSimulator never sends samples for (the monitor draws them itself).</summary>
    public const string AsystolePathology = "asystole";
    public const string TorsadesPathology = "torsades";

    /// <summary>
    /// Wire name of a rhythm: sinus, afib, aflutter, svt, vtach, vfib, torsades, asystole, avb3, paced, recorded.
    /// </summary>
    public static string Rhythm(EcgRhythm rhythm) => rhythm switch
    {
        EcgRhythm.Sinus => "sinus",
        EcgRhythm.AtrialFibrillation => "afib",
        EcgRhythm.AtrialFlutter => "aflutter",
        EcgRhythm.Svt => "svt",
        EcgRhythm.VentricularTachycardia => "vtach",
        EcgRhythm.VentricularFibrillation => "vfib",
        EcgRhythm.Torsades => "torsades",
        EcgRhythm.Asystole => "asystole",
        EcgRhythm.CompleteAvBlock => "avb3",
        EcgRhythm.Paced => "paced",
        EcgRhythm.Recorded => "recorded",
        _ => "sinus",
    };

    /// <summary>Parses a wire rhythm name (a few common aliases are accepted too).</summary>
    public static EcgRhythm? ParseRhythm(string? name) => Key(name) switch
    {
        "sinus" or "sr" or "nsr" => EcgRhythm.Sinus,
        "afib" or "atrial_fibrillation" => EcgRhythm.AtrialFibrillation,
        "aflutter" or "atrial_flutter" => EcgRhythm.AtrialFlutter,
        "svt" => EcgRhythm.Svt,
        "vtach" or "vt" or "ventricular_tachycardia" => EcgRhythm.VentricularTachycardia,
        "vfib" or "vf" or "ventricular_fibrillation" => EcgRhythm.VentricularFibrillation,
        "torsades" or "tdp" => EcgRhythm.Torsades,
        "asystole" => EcgRhythm.Asystole,
        "avb3" or "3avb" or "chb" or "complete_av_block" => EcgRhythm.CompleteAvBlock,
        "paced" or "pacemaker" => EcgRhythm.Paced,
        "recorded" => EcgRhythm.Recorded,
        _ => null,
    };

    /// <summary>
    /// MatrSim Labor's <c>maternal.ecgRhythm</c>: <c>sinus</c>, <c>svt</c>, <c>vt</c>, <c>vf</c>, <c>asystole</c>, <c>af</c>.
    /// <c>af</c> is atrial fibrillation here (the CardioSimulator acronym AF means flutter, see <see cref="RhythmFromAcronym"/>);
    /// <c>recorded</c> needs samples a labour state never carries, so it is not accepted.
    /// </summary>
    public static EcgRhythm? ParseLaborRhythm(string? name) =>
        Key(name) == "af" ? EcgRhythm.AtrialFibrillation : ParseRhythm(name) is { } r && r != EcgRhythm.Recorded ? r : null;

    /// <summary>
    /// CardioSimulator taxonomy acronym → the synthetic rhythm PatientVision draws for it (used when a <c>start</c>
    /// names a rhythm whose samples were never sent): SR, AFIB, AF (= flutter), SVT/AVNRT/AVRT, PVT/VT, VFIB/VFL,
    /// TDP, 3AVB, APACE, ASYSTOLE.
    /// </summary>
    public static EcgRhythm? RhythmFromAcronym(string? acronym) => acronym?.Trim().ToUpperInvariant() switch
    {
        "SR" => EcgRhythm.Sinus,
        "AFIB" => EcgRhythm.AtrialFibrillation,
        "AF" => EcgRhythm.AtrialFlutter,
        "SVT" or "AVNRT" or "AVRT" => EcgRhythm.Svt,
        "PVT" or "VT" => EcgRhythm.VentricularTachycardia,
        "VFIB" or "VFL" => EcgRhythm.VentricularFibrillation,
        "TDP" => EcgRhythm.Torsades,
        "3AVB" => EcgRhythm.CompleteAvBlock,
        "APACE" => EcgRhythm.Paced,
        "ASYSTOLE" => EcgRhythm.Asystole,
        _ => null,
    };

    /// <summary>The synthetic rhythm for CardioSimulator's built-in ids <c>asystole</c> / <c>torsades</c>.</summary>
    public static EcgRhythm? SyntheticPathology(string? pathology) => Key(pathology) switch
    {
        AsystolePathology => EcgRhythm.Asystole,
        TorsadesPathology => EcgRhythm.Torsades,
        _ => null,
    };

    public static string Priority(AlarmPriority priority) => priority switch
    {
        AlarmPriority.High => "high",
        AlarmPriority.Medium => "medium",
        _ => "inop",
    };

    /// <summary>high | red | crisis → High; medium | yellow | low | warning → Medium; inop | cyan | technical → Inop.</summary>
    public static AlarmPriority? ParsePriority(string? name) => Key(name) switch
    {
        "high" or "red" or "crisis" => AlarmPriority.High,
        "medium" or "yellow" or "low" or "warning" => AlarmPriority.Medium,
        "inop" or "cyan" or "technical" => AlarmPriority.Inop,
        _ => null,
    };

    public static string Category(PatientCategory category) => category switch
    {
        PatientCategory.Pediatric => "pediatric",
        PatientCategory.Neonatal => "neonatal",
        _ => "adult",
    };

    public static PatientCategory? ParseCategory(string? name) => Key(name) switch
    {
        "adult" or "adu" => PatientCategory.Adult,
        "pediatric" or "paediatric" or "ped" => PatientCategory.Pediatric,
        "neonatal" or "neonate" or "neo" => PatientCategory.Neonatal,
        _ => null,
    };

    public static string Audio(AlarmAudioState state) => state switch
    {
        AlarmAudioState.Paused => "paused",
        AlarmAudioState.Off => "off",
        _ => "normal",
    };

    /// <summary>Capnogram shape names: normal / rectangular = 0, shark_fin = 1, irregular = 2.</summary>
    public static int? ParseCapnoShape(string? name) => Key(name) switch
    {
        "normal" or "rectangular" => (int)CapnoShape.Normal,
        "shark_fin" or "sharkfin" => (int)CapnoShape.SharkFin,
        "irregular" => (int)CapnoShape.Irregular,
        _ => null,
    };

    /// <summary>NeoCryBaby breath type, Russian UI names folded to <c>full</c>/<c>left</c>/<c>right</c>/<c>seesaw</c>.</summary>
    public static string? NormalizeBreathType(string? value) => Key(value) switch
    {
        null or "" => null,
        "full" or "полное" => "full",
        "left" or "левое" => "left",
        "right" or "правое" => "right",
        "seesaw" or "качели" => "seesaw",
        var other => other,
    };

    private static string? Key(string? name) => name?.Trim().ToLowerInvariant();
}
