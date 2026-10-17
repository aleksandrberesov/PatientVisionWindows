namespace PatientVision.Core.Network;

/// <summary>
/// 12-lead vocabulary of the CardioSimulator <c>rhythm</c>/<c>points</c> messages. Declaration order is the
/// canonical lead order (I, II, III, aVR, aVL, aVF, V1..V6); <see cref="object.ToString"/> is the wire token.
/// </summary>
public enum EcgLead
{
    I,
    II,
    III,
    aVR,
    aVL,
    aVF,
    V1,
    V2,
    V3,
    V4,
    V5,
    V6,
}

/// <summary>Lead token helpers (same rules as CardioSimulator's <c>Leads</c> and TemplateTCPServer).</summary>
public static class EcgLeads
{
    private static readonly string[] Tokens = Enum.GetNames<EcgLead>();

    /// <summary>All leads in canonical order.</summary>
    public static readonly IReadOnlyList<EcgLead> All = Enum.GetValues<EcgLead>();

    /// <summary>The wire token of a lead, e.g. <c>"aVR"</c>, without allocating.</summary>
    public static string ToToken(EcgLead lead) => Tokens[(int)lead];

    /// <summary>Parses a lead token, trimming whitespace and ignoring case; null when unknown.</summary>
    public static EcgLead? FromToken(string? raw)
    {
        if (raw is null) return null;
        var trimmed = raw.AsSpan().Trim();
        for (var i = 0; i < Tokens.Length; i++)
        {
            if (trimmed.Equals(Tokens[i], StringComparison.OrdinalIgnoreCase)) return (EcgLead)i;
        }
        return null;
    }
}
