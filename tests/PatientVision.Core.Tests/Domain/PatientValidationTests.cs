using PatientVision.Core.Domain;
using PatientVision.Core.Localization;
using PatientVision.Core.Tests.Alarms;

namespace PatientVision.Core.Tests.Domain;

[Collection(GlobalLanguageCollection.Name)]
public sealed class PatientValidationTests : IDisposable
{
    private readonly string _previousLanguage = Strings.Current;

    public void Dispose() => Strings.Current = _previousLanguage;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("   \t\r\n  ")]
    public void ValidateRequired_RejectsEmptyOrWhitespace(string? value)
    {
        Strings.Current = "en";
        Assert.Equal("This field is required", PatientValidation.ValidateRequired(value));

        Strings.Current = "ru";
        Assert.Equal("Заполните обязательное поле", PatientValidation.ValidateRequired(value));
    }

    [Theory]
    [InlineData("John Smith")]
    [InlineData("  ICU 25  ")]
    [InlineData("Иванов И.И.")]
    public void ValidateRequired_AcceptsNonBlank(string value)
    {
        Assert.Null(PatientValidation.ValidateRequired(value));
    }

    [Fact]
    public void NonBlankOr_FallsBackOnBlankAndTrimsNonBlank()
    {
        Assert.Equal("John Smith", PatientValidation.NonBlankOr(null, "John Smith"));
        Assert.Equal("John Smith", PatientValidation.NonBlankOr("", "John Smith"));
        Assert.Equal("John Smith", PatientValidation.NonBlankOr("   ", "John Smith"));
        Assert.Equal("Jane Doe", PatientValidation.NonBlankOr("  Jane Doe  ", "John Smith"));
    }

    [Fact]
    public void HasRequiredFields_MatchesDefaultsAndDetectsBlank()
    {
        var patient = new PatientInfo();
        Assert.True(PatientValidation.HasRequiredFields(patient));

        patient.Name = "   ";
        Assert.False(PatientValidation.HasRequiredFields(patient));

        patient.Name = "Jane Doe";
        patient.Bed = "";
        Assert.False(PatientValidation.HasRequiredFields(patient));

        patient.Bed = "Ward 3";
        patient.Unit = "";
        Assert.False(PatientValidation.HasRequiredFields(patient));

        patient.Unit = "Surgery";
        patient.Mrn = "";
        Assert.True(PatientValidation.HasRequiredFields(patient));
    }
}
