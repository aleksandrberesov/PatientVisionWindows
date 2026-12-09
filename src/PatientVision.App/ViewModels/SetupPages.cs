using System.Globalization;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;
using PatientVision.Core.Network;

namespace PatientVision.App.ViewModels;

/// <summary>Builders of the Main Setup pages that need no callbacks (patient, alarms, display, sound, about).</summary>
public static class SetupPages
{

    public static readonly IReadOnlyList<double> EcgGains = new[] { 0.5, 1.0, 2.0, 4.0 };

    public static SetupGroup[] Patient() => new[]
    {
        new SetupGroup(Strings.S("setup_grp_patient", "Patient"), new SetupItem[]
        {
            RequiredText(Strings.S("setup_patient_name", "Name"), p => p.Name, (p, v) => p.Name = v, 48),
            RequiredText(Strings.S("setup_patient_bed", "Bed"), p => p.Bed, (p, v) => p.Bed = v, 24),
            RequiredText(Strings.S("setup_patient_unit", "Care unit"), p => p.Unit, (p, v) => p.Unit = v, 48),
            OptionalText(Strings.S("setup_patient_mrn", "MRN / patient ID"), p => p.Mrn, (p, v) => p.Mrn = v, 32),
        }),
        new SetupGroup(Strings.S("setup_grp_demographics", "Demographics"), new SetupItem[]
        {
            new ChoiceField(Strings.S("setup_patient_category", "Category"), new[]
                {
                    new ChoiceOption(Strings.S("setup_category_adult", "Adult"), PatientCategory.Adult),
                    new ChoiceOption(Strings.S("setup_category_pediatric", "Pediatric"), PatientCategory.Pediatric),
                    new ChoiceOption(Strings.S("setup_category_neonatal", "Neonatal"), PatientCategory.Neonatal),
                },
                c => c.State.Patient.Category, (c, v) => { if (v is PatientCategory k) c.State.Patient.Category = k; }),
            new ChoiceField(Strings.S("setup_patient_gender", "Gender"), new[]
                {
                    new ChoiceOption(Strings.S("setup_gender_unknown", "Not specified"), null),
                    new ChoiceOption(Strings.S("setup_gender_male", "Male"), 0),
                    new ChoiceOption(Strings.S("setup_gender_female", "Female"), 1),
                },
                c => c.State.Patient.Gender, (c, v) => c.State.Patient.Gender = v as int?),
            Optional(Strings.S("setup_patient_age", "Age"), new(0, 120, 1), Units.Years, p => p.AgeYears, (p, v) => p.AgeYears = v),
            Optional(Strings.S("setup_patient_weight", "Weight"), new(0.3, 300, 0.5, 1), Units.Kg, p => p.WeightKg, (p, v) => p.WeightKg = v),
            Optional(Strings.S("setup_patient_height", "Height"), new(20, 250, 1), Units.Cm, p => p.HeightCm, (p, v) => p.HeightCm = v),
        }),
    };

    /// <summary>Alarm limits grouped by parameter, after an audio group holding <paramref name="alarmVolume"/>.</summary>
    public static SetupGroup[] Alarms(SliderField alarmVolume)
    {
        var groups = new List<SetupGroup>
        {
            new(Strings.S("setup_grp_alarm_audio", "Alarm audio"), new SetupItem[] { alarmVolume }),
        };
        foreach (var key in ParameterCatalog.Keys)
        {
            var limits = ParameterCatalog.LimitFields(key);
            if (limits.Count > 0) groups.Add(new SetupGroup(ParameterCatalog.Title(key), limits));
        }
        return groups.ToArray();
    }

    public static SetupGroup[] Display()
    {
        var leads = EcgLeads.All.Select(l => new ChoiceOption(EcgLeads.ToToken(l), EcgLeads.ToToken(l))).ToArray();
        var gains = EcgGains.Select(g => new ChoiceOption("x" + g.ToString("0.##", CultureInfo.InvariantCulture), g)).ToArray();
        return new[]
        {
            new SetupGroup(Strings.S("setup_grp_waves", "Waves"), new SetupItem[]
            {
                Sweep(Strings.S("setup_sweep_cardiac", "ECG / pressure sweep speed"), SweepSpeeds.CardiacOptionsMmPerSec,
                    SweepSpeeds.CardiacPxPerSec, s => s.CardiacSweepPxPerSec, (s, v) => s.CardiacSweepPxPerSec = v),
                Sweep(Strings.S("setup_sweep_resp", "Respiratory sweep speed"), SweepSpeeds.RespOptionsMmPerSec,
                    SweepSpeeds.RespPxPerSec, s => s.RespSweepPxPerSec, (s, v) => s.RespSweepPxPerSec = v),
                new ChoiceField(Strings.S("setup_ecg_top_lead", "Upper ECG lead"), leads,
                    c => c.State.Ecg.TopLead, (c, v) => { if (v is string l) c.State.Ecg.TopLead = l; }, MatchLead)
                    { Change = SetupChange.Structural | SetupChange.Traces },
                new ChoiceField(Strings.S("setup_ecg_bottom_lead", "Lower ECG lead"), leads,
                    c => c.State.Ecg.BottomLead, (c, v) => { if (v is string l) c.State.Ecg.BottomLead = l; }, MatchLead)
                    { Change = SetupChange.Structural | SetupChange.Traces },
                new ChoiceField(Strings.S("setup_ecg_gain", "ECG gain"), gains,
                    c => c.State.Settings.EcgGain, (c, v) => { if (v is double g) c.State.Settings.EcgGain = g; }, ChoiceField.NearestDouble)
                    { Change = SetupChange.Traces },
            }),
            new SetupGroup(Strings.S("setup_grp_clock_language", "Clock and language"), new SetupItem[]
            {
                new ToggleField(Strings.S("setup_clock_24h", "24-hour clock"),
                    c => c.State.Settings.Use24HourClock, (c, v) => c.State.Settings.Use24HourClock = v),
                Language(),
            }),
        };
    }

    public static SliderField AlarmVolume() => Volume(Strings.S("setup_alarm_volume", "Alarm volume"),
        s => s.AlarmVolume, (s, v) => s.AlarmVolume = v);

    public static SliderField QrsVolume() => Volume(Strings.S("setup_qrs_volume", "QRS tone volume"),
        s => s.QrsVolume, (s, v) => s.QrsVolume = v);

    public static ToggleField QrsTone() => new(Strings.S("setup_qrs_tone", "QRS tone"),
        c => c.State.Settings.QrsToneEnabled, (c, v) => c.State.Settings.QrsToneEnabled = v);

    public static SetupGroup[] About(string version, string dataFolder) => new[]
    {
        new SetupGroup(Strings.S("setup_grp_about", "PatientVision"), new SetupItem[]
        {
            new InfoItem(Strings.S("setup_about_version", "Version"), version),
            new InfoItem(Strings.S("setup_about_project", "Project"), Strings.S("setup_about_project_value", "VLN Project simulation environment")),
            new InfoItem(string.Empty, Strings.S("setup_about_description",
                "Bedside patient monitor simulator for medical training. Driven over TCP by NeoCryBaby, CardioSimulator and other VLN apps, or locally from this setup."),
                InfoTone.Secondary),
            new InfoItem(string.Empty, Strings.S("setup_about_disclaimer",
                "For training only. Not a medical device; never use for patient monitoring or diagnosis."),
                InfoTone.Warning),
            new InfoItem(Strings.S("setup_about_data_folder", "Data folder"), dataFolder, InfoTone.Secondary),
        }),
        new SetupGroup(Strings.S("setup_grp_licenses", "Third-party licences"), new SetupItem[]
        {
            new InfoItem("Roboto", Strings.S("setup_license_roboto", "Font by Google, Apache License 2.0")),
            new InfoItem("Win2D", "MIT License"),
            new InfoItem("Windows App SDK / WinUI 3", "MIT License"),
            new InfoItem("CommunityToolkit.Mvvm", "MIT License"),
        }),
    };

    private static ChoiceField Sweep(string label, IReadOnlyList<double> speedsMmPerSec, Func<double, double> toPxPerSec,
        Func<MonitorSettings, double> get, Action<MonitorSettings, double> set)
    {
        var options = speedsMmPerSec
            .Select(mm => new ChoiceOption(
                mm.ToString("0.###", CultureInfo.InvariantCulture) + " " + Units.MmPerSec, toPxPerSec(mm)))
            .ToArray();
        return new ChoiceField(label, options, c => get(c.State.Settings),
            (c, v) => { if (v is double px) set(c.State.Settings, px); }, ChoiceField.NearestDouble)
        {
            Change = SetupChange.Traces,
        };
    }

    private static ChoiceField Language()
    {
        var tags = Strings.Available.OrderBy(t => t == "en" ? 0 : 1).ThenBy(t => t, StringComparer.Ordinal).ToArray();
        var options = tags.Select(t => new ChoiceOption(NativeName(t), t)).ToArray();
        return new ChoiceField(Strings.S("setup_language", "Language"), options,
            c => Normalize(c.State.Settings.LanguageTag, tags), (c, v) => { if (v is string t) c.State.Settings.LanguageTag = t; })
        {
            Change = SetupChange.Language,
        };
    }

    private static string Normalize(string? tag, IReadOnlyList<string> tags)
    {
        var t = (tag ?? "en").Trim().ToLowerInvariant();
        var dash = t.IndexOfAny(new[] { '-', '_' });
        if (dash > 0) t = t[..dash];
        return tags.Contains(t) ? t : "en";
    }

    private static string NativeName(string tag)
    {
        try
        {
            var name = CultureInfo.GetCultureInfo(tag).NativeName;
            return name.Length > 0 ? char.ToUpper(name[0], CultureInfo.GetCultureInfo(tag)) + name[1..] : tag;
        }
        catch (CultureNotFoundException)
        {
            return tag;
        }
    }

    private static int MatchLead(IReadOnlyList<ChoiceOption> options, object? value)
    {
        var lead = EcgLeads.FromToken(value as string);
        if (lead is null) return -1;
        var token = EcgLeads.ToToken(lead.Value);
        for (var i = 0; i < options.Count; i++)
        {
            if (Equals(options[i].Value, token)) return i;
        }
        return -1;
    }

    private static SliderField Volume(string label, Func<MonitorSettings, int> get, Action<MonitorSettings, int> set) =>
        new(label, new NumberSpec(0, 10, 1), c => get(c.State.Settings), (c, v) => { if (v is { } d) set(c.State.Settings, (int)Math.Round(d)); });

    private static TextField RequiredText(string label, Func<PatientInfo, string> get, Action<PatientInfo, string> set, int maxLength) =>
        new(label, c => get(c.State.Patient), (c, v) => set(c.State.Patient, v)) { MaxLength = maxLength, IsRequired = true };

    private static TextField OptionalText(string label, Func<PatientInfo, string> get, Action<PatientInfo, string> set, int maxLength) =>
        new(label, c => get(c.State.Patient), (c, v) => set(c.State.Patient, v))
        {
            MaxLength = maxLength,
            Placeholder = Strings.S("setup_not_set", "not set"),
        };

    private static NumberField Optional(string label, NumberSpec spec, string unit,
        Func<PatientInfo, double?> get, Action<PatientInfo, double?> set) =>
        new(label, spec, unit, c => get(c.State.Patient), (c, v) => set(c.State.Patient, v))
        {
            AllowEmpty = true,
            EmptyText = Strings.S("setup_not_set", "not set"),
        };
}
