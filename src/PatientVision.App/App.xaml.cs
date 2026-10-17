using Microsoft.UI.Xaml;
using PatientVision.App.Services;

namespace PatientVision.App;

public partial class App : Application
{
    public static Window? MainWindow { get; private set; }

    public static string CrashLogPath => Path.Combine(AppPaths.Root, "crash.log");

    public App()
    {
        InitializeComponent();
        UnhandledException += OnUnhandledException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var options = LaunchOptions.Parse(Environment.GetCommandLineArgs());

        if (options.SnapshotPath != null)
        {
            // Headless render of the monitor in design space (1080x1840) for comparison with the
            // concept image; no window is shown. See tools\compare_concept.py.
            var code = SnapshotRenderer.Run(options);
            Environment.Exit(code);
            return;
        }

        MainWindow = new MainWindow(options);
        MainWindow.Activate();
    }

    private static void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        try
        {
            AppPaths.EnsureRoot();
            File.AppendAllText(CrashLogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e.Exception}\n\n");
        }
        catch
        {
            // Never throw from the crash handler.
        }
    }
}
