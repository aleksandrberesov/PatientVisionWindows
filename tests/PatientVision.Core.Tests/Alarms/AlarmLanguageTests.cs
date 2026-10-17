using PatientVision.Core.Alarms;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;

namespace PatientVision.Core.Tests.Alarms;

/// <summary>Switches the global UI language, so it must never run beside tests that assert English text.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GlobalLanguageCollection
{
    public const string Name = "Global UI language";
}

[Collection(GlobalLanguageCollection.Name)]
public sealed class AlarmLanguageTests
{
    [Fact]
    public void TextsFollowTheUiLanguage()
    {
        var h = new AlarmHarness();
        h.State.Ecg.HeartRate = 135;
        h.State.Spo2.Spo2 = 75;
        h.State.Ecg.LeadsOff = false;
        h.Run();
        Assert.Equal("HR 135 > 120", h.Find("HR_HIGH")!.Text);
        Assert.Equal("Desat", h.Find(AlarmCodes.Desat)!.Text);

        var previous = Strings.Current;
        try
        {
            Strings.Current = "ru";
            h.Run();
            Assert.Equal("ЧСС 135 > 120", h.Find("HR_HIGH")!.Text);
            Assert.Equal("Десатурация", h.Find(AlarmCodes.Desat)!.Text);

            h.State.Ecg.LeadsOff = true;
            h.Run();
            Assert.Equal("ЭЛЕКТРОДЫ ОТКЛ.", h.Find(AlarmCodes.LeadsOff)!.Text);
        }
        finally
        {
            Strings.Current = previous;
        }

        h.Run();
        Assert.Equal("LEADS OFF", h.Find(AlarmCodes.LeadsOff)!.Text);
        Assert.Equal("Desat", h.Find(AlarmCodes.Desat)!.Text);
        Assert.Equal(AlarmPriority.High, h.Alarms[0].Priority);
    }
}
