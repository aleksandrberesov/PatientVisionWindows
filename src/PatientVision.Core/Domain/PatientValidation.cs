using PatientVision.Core.Localization;

namespace PatientVision.Core.Domain;

/// <summary>Validation and fallback helpers for required patient identity fields.</summary>
public static class PatientValidation
{
    /// <summary>Localized error shown when a required setup field is empty or whitespace-only.</summary>
    public static string RequiredError() => Strings.S("setup_field_required", "This field is required");

    /// <summary>Returns null when <paramref name="value"/> contains non-whitespace characters, otherwise <see cref="RequiredError"/>.</summary>
    public static string? ValidateRequired(string? value) =>
        string.IsNullOrWhiteSpace(value) ? RequiredError() : null;

    /// <summary>Returns <paramref name="value"/> trimmed when non-blank, otherwise <paramref name="fallback"/>.</summary>
    public static string NonBlankOr(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    /// <summary>True when all required patient header fields (Name, Bed, Unit) are non-blank.</summary>
    public static bool HasRequiredFields(PatientInfo patient) =>
        !string.IsNullOrWhiteSpace(patient.Name)
        && !string.IsNullOrWhiteSpace(patient.Bed)
        && !string.IsNullOrWhiteSpace(patient.Unit);
}
