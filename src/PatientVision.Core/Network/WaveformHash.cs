namespace PatientVision.Core.Network;

/// <summary>
/// CardioSimulator's rhythm content fingerprint (<c>AppViewModel.WaveformHash</c>): 64-bit FNV-1a over every lead,
/// leads visited in ordinal order of their token (I, II, III, V1…V6, aVF, aVL, aVR); per lead the UTF-16 chars of
/// the token, the byte <c>'|'</c>, then each sample as 4 little-endian bytes of <c>(uint)s</c>. Output: 16 lowercase
/// hex chars. Recomputing it from a received <c>rhythm</c> gives the same value the client put in its <c>query</c>.
/// </summary>
public static class WaveformHash
{
    private const ulong Offset = 14695981039346656037UL;
    private const ulong Prime = 1099511628211UL;

    /// <summary>Leads in ordinal token order.</summary>
    private static readonly EcgLead[] OrdinalOrder =
        EcgLeads.All.OrderBy(EcgLeads.ToToken, StringComparer.Ordinal).ToArray();

    public static string Compute(IReadOnlyDictionary<EcgLead, int[]> leads)
    {
        var h = Offset;
        foreach (var lead in OrdinalOrder)
        {
            if (!leads.TryGetValue(lead, out var samples) || samples is null) continue;
            foreach (var ch in EcgLeads.ToToken(lead)) h = (h ^ ch) * Prime;
            h = (h ^ (byte)'|') * Prime;
            foreach (var s in samples)
            {
                var u = (uint)s;
                h = (h ^ (byte)u) * Prime;
                h = (h ^ (byte)(u >> 8)) * Prime;
                h = (h ^ (byte)(u >> 16)) * Prime;
                h = (h ^ (byte)(u >> 24)) * Prime;
            }
        }
        return h.ToString("x16");
    }
}
