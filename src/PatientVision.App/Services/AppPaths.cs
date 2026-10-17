namespace PatientVision.App.Services;

/// <summary>Per-user data folder: %LOCALAPPDATA%\PatientVision (prefs.json, crash.log, traffic logs).</summary>
public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PatientVision");

    public static string PrefsFile => Path.Combine(Root, "prefs.json");

    public static void EnsureRoot() => Directory.CreateDirectory(Root);
}
