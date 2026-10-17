namespace PatientVision.Core.Waveforms;

/// <summary>Every waveform the engine can produce. Units: ECG mV; Pleth normalised 0..1;
/// ABP / CVP / PAP / CO2 mmHg; Paw cmH2O; Flow L/min; Resp normalised 0..1.</summary>
public enum WaveChannel
{
    EcgI,
    EcgII,
    EcgIII,
    EcgAVR,
    EcgAVL,
    EcgAVF,
    EcgV1,
    EcgV2,
    EcgV3,
    EcgV4,
    EcgV5,
    EcgV6,
    Pleth,
    Abp,
    Cvp,
    Pap,
    Paw,
    Flow,
    Co2,
    Resp,
}

public static class WaveChannels
{
    public static readonly WaveChannel[] EcgLeads =
    {
        WaveChannel.EcgI, WaveChannel.EcgII, WaveChannel.EcgIII,
        WaveChannel.EcgAVR, WaveChannel.EcgAVL, WaveChannel.EcgAVF,
        WaveChannel.EcgV1, WaveChannel.EcgV2, WaveChannel.EcgV3,
        WaveChannel.EcgV4, WaveChannel.EcgV5, WaveChannel.EcgV6,
    };

    public static bool IsEcg(this WaveChannel c) => c <= WaveChannel.EcgV6;

    /// <summary>Lead token as used on the wire and on screen ("I", "aVR", "V1").</summary>
    public static string LeadToken(this WaveChannel c) => c switch
    {
        WaveChannel.EcgI => "I",
        WaveChannel.EcgII => "II",
        WaveChannel.EcgIII => "III",
        WaveChannel.EcgAVR => "aVR",
        WaveChannel.EcgAVL => "aVL",
        WaveChannel.EcgAVF => "aVF",
        WaveChannel.EcgV1 => "V1",
        WaveChannel.EcgV2 => "V2",
        WaveChannel.EcgV3 => "V3",
        WaveChannel.EcgV4 => "V4",
        WaveChannel.EcgV5 => "V5",
        WaveChannel.EcgV6 => "V6",
        _ => c.ToString(),
    };

    /// <summary>Case-insensitive lead token → channel; null when not an ECG lead.</summary>
    public static WaveChannel? FromLeadToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        foreach (var c in EcgLeads)
            if (string.Equals(c.LeadToken(), token.Trim(), StringComparison.OrdinalIgnoreCase))
                return c;
        return null;
    }
}
