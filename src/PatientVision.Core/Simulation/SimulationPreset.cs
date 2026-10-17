using PatientVision.Core.Localization;

namespace PatientVision.Core.Simulation;

/// <summary>A clinical simulation preset (see <see cref="SimulationPresets"/>).</summary>
/// <param name="Id">Stable id used on the wire and in settings, e.g. "vtach".</param>
/// <param name="NameKey">Catalog key of the display name ("preset_&lt;id&gt;").</param>
/// <param name="FallbackName">English name used when the catalog lacks the key.</param>
public sealed record SimulationPreset(string Id, string NameKey, string FallbackName)
{
    /// <summary>Display name in the current UI language.</summary>
    public string Name => Strings.S(NameKey, FallbackName);
}
