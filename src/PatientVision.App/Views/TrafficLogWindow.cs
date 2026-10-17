using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using PatientVision.Core.Localization;
using PatientVision.Core.Network;
using Windows.Graphics;

namespace PatientVision.App.Views;

/// <summary>
/// The server traffic log: a separate top-level window hosting a <see cref="TrafficLogView"/> over the
/// monitor server's <see cref="TcpTrafficLog"/>, so an instructor can watch the TCP conversation live while
/// using the monitor. Single instance (port of CardioSimulator's ServerTrafficWindow). It follows the UI
/// language by itself and closes with the main window (otherwise the process would stay alive).
/// </summary>
public static class TrafficLogWindow
{
    /// <summary>Initial size in DIPs, scaled by the window's DPI and clamped to the work area.</summary>
    private const int DefaultWidth = 1100;
    private const int DefaultHeight = 720;

    /// <summary>Minimum size in DIPs: below this the one-row toolbar starts to clip.</summary>
    private const int MinimumWidth = 860;
    private const int MinimumHeight = 520;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    private static Window? _window;
    private static TrafficLogView? _view;
    private static Window? _mainWindow;

    /// <summary>True while the log window is open.</summary>
    public static bool IsOpen => _window is not null;

    /// <summary>Opens the single log window, or brings it to the front if it is already open.</summary>
    /// <param name="log">The server's traffic log.</param>
    /// <param name="status">Server status line (listening ports, connected sessions), polled every second.</param>
    public static void ShowOrActivate(TcpTrafficLog log, Func<string> status)
    {
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(status);
        if (_window is not null)
        {
            BringToFront(_window);
            return;
        }

        var view = new TrafficLogView(log, status);
        var window = new Window { Content = view, Title = BuildTitle() };
        _window = window;
        _view = view;
        _mainWindow = App.MainWindow;

        try
        {
            window.AppWindow.TitleBar.PreferredTheme = TitleBarTheme.Dark;
        }
        catch
        {
            // Title-bar theming unsupported on this OS/runtime: keep the system caption colours.
        }
        PlaceWindow(window, _mainWindow);
        TrySetIcon(window);

        window.Closed += OnWindowClosed;
        Strings.Changed += OnStringsChanged;
        if (_mainWindow is not null) _mainWindow.Closed += OnMainWindowClosed;

        window.Activate();
    }

    /// <summary>Closes the log window if it is open, releasing every subscription first.</summary>
    public static void CloseIfOpen()
    {
        var window = _window;
        if (window is null) return;
        Detach();
        try
        {
            window.Close();
        }
        catch
        {
            // already closing
        }
    }

    private static void OnWindowClosed(object sender, WindowEventArgs args) => Detach();

    private static void OnMainWindowClosed(object sender, WindowEventArgs args)
    {
        if (args.Handled) return; // the close was cancelled: the app stays up, so does the log
        CloseIfOpen();
    }

    private static void OnStringsChanged()
    {
        var window = _window;
        if (window is null) return;
        if (window.DispatcherQueue.HasThreadAccess) window.Title = BuildTitle();
        else window.DispatcherQueue.TryEnqueue(() => { if (_window is not null) _window.Title = BuildTitle(); });
    }

    /// <summary>Unsubscribes every handler registered at open (window, language, main window, view). Idempotent.</summary>
    private static void Detach()
    {
        var window = _window;
        if (window is null) return;
        window.Closed -= OnWindowClosed;
        Strings.Changed -= OnStringsChanged;
        if (_mainWindow is not null) _mainWindow.Closed -= OnMainWindowClosed;
        _view?.Detach();
        _window = null;
        _view = null;
        _mainWindow = null;
    }

    private static string BuildTitle() =>
        $"{Strings.S("log_title", "Server traffic log")} — {Strings.S("app_name", "PatientVision")}";

    private static void BringToFront(Window window)
    {
        try
        {
            if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
            {
                presenter.Restore();
            }
        }
        catch
        {
            // activation below still brings it forward
        }
        window.Activate();
    }

    /// <summary>Centres the window on the main window's monitor. AppWindow sizes are physical pixels: first move
    /// it onto the target work area (a monitor of another DPI rescales it there), then size it by its own DPI.</summary>
    private static void PlaceWindow(Window window, Window? owner)
    {
        RectInt32 work;
        double scale;
        try
        {
            var anchor = owner ?? window;
            work = DisplayArea.GetFromWindowId(anchor.AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            window.AppWindow.MoveAndResize(new RectInt32(
                work.X + work.Width / 4, work.Y + work.Height / 4,
                Math.Max(1, work.Width / 2), Math.Max(1, work.Height / 2)));

            var dpi = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(window));
            scale = dpi > 0 ? dpi / 96.0 : 1.0;
            var width = Math.Min((int)Math.Round(DefaultWidth * scale), work.Width);
            var height = Math.Min((int)Math.Round(DefaultHeight * scale), work.Height);
            window.AppWindow.MoveAndResize(new RectInt32(
                work.X + (work.Width - width) / 2, work.Y + (work.Height - height) / 2, width, height));
        }
        catch
        {
            try
            {
                window.AppWindow.Resize(new SizeInt32(DefaultWidth, DefaultHeight));
            }
            catch
            {
                // keep the OS default placement
            }
            return;
        }

        try
        {
            if (window.AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.PreferredMinimumWidth = Math.Min((int)Math.Round(MinimumWidth * scale), work.Width);
                presenter.PreferredMinimumHeight = Math.Min((int)Math.Round(MinimumHeight * scale), work.Height);
            }
        }
        catch
        {
            // Unsupported on this runtime: no minimum size.
        }
    }

    private static void TrySetIcon(Window window)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            if (File.Exists(path)) window.AppWindow.SetIcon(path);
        }
        catch
        {
            // cosmetic only
        }
    }
}
