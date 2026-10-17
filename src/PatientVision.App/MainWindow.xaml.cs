using System.Diagnostics;
using System.Numerics;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using PatientVision.App.Rendering;
using PatientVision.App.Services;
using PatientVision.App.Views;
using PatientVision.Core.Localization;
using PatientVision.Core.Network;
using Windows.Graphics;
using VirtualKey = Windows.System.VirtualKey;

namespace PatientVision.App;

public sealed partial class MainWindow : Window
{
    private readonly MonitorHost _host = new(interactive: true);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly LaunchOptions _options;
    private readonly SetupCallbacks _callbacks;
    private double _lastTick;
    private Matrix3x2 _designToScreen = Matrix3x2.Identity;
    private string? _pressedParameter;
    private long _frames;
    private long _draws;
    private SelfTest? _selfTest;

    public MainWindow(LaunchOptions options)
    {
        _options = options;
        InitializeComponent();
        Title = "PatientVision";
        ConfigureWindow();

        Strings.Current = options.Language ?? _host.State.Settings.LanguageTag;
        _host.State.Settings.LanguageTag = Strings.Current;

        _callbacks = new SetupCallbacks
        {
            ApplyNetwork = () => _host.StartServer(BuildServerOptions()),
            NetworkStatus = _host.DescribeServer,
            OpenTrafficLog = OpenTrafficLog,
            TestSound = _host.PlayTestSound,
            ResetTraces = _host.Renderer.ResetTraces,
            NbpStartStop = _host.NbpStartStop,
            NbpModeChanged = (mode, minutes) => _host.SetNbpMode(mode, minutes),
        };
        _host.SetupRequested += OpenSetup;
        _host.TrafficLogRequested += OpenTrafficLog;

        if (_host.Prefs?.AutoStartServer != false) _host.StartServer(BuildServerOptions());

        // Frames are driven by the compositor (every display refresh), not a DispatcherQueueTimer: the
        // monitor must keep sweeping while a setup ContentDialog is open. A plain CanvasControl (not
        // CanvasAnimatedControl) keeps the window capturable with PrintWindow / App Clicker.
        CompositionTarget.Rendering += OnRendering;
        if (options.SelfTest) _selfTest = new SelfTest(this);

        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= OnRendering;
            TrafficLogWindow.CloseIfOpen();
            _host.Dispose();
        };
        RootGrid.Loaded += (_, _) => RootGrid.Focus(FocusState.Programmatic);
    }

    public MonitorHost Host => _host;

    private MonitorServerOptions BuildServerOptions()
    {
        var ports = _options.Ports.Count > 0 ? _options.Ports.ToArray() : null;
        var o = _host.Prefs?.BuildServerOptions(ports) ?? new MonitorServerOptions();
        if (!System.Net.IPAddress.TryParse(_options.BindAddress, out var bind)) return o;
        return new MonitorServerOptions
        {
            Ports = o.Ports,
            BindAddress = bind,
            UpstreamHost = o.UpstreamHost,
            UpstreamPort = o.UpstreamPort,
            RelayPort = o.RelayPort,
        };
    }

    private void OnRendering(object? sender, object e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var dt = now - _lastTick;
        _lastTick = now;
        _host.Tick(dt);
        _frames++;
        _selfTest?.Step(now);
        MonitorCanvas.Invalidate();
    }

    /// <summary>Scripted check for tools\selftest.ps1: dialogs must not stop the monitor's frame loop.</summary>
    private sealed class SelfTest(MainWindow w)
    {
        private readonly string _log = Path.Combine(AppPaths.Root, "selftest.log");
        private int _stage;
        private double _nextLog;

        public void Step(double t)
        {
            if (_stage == 0)
            {
                AppPaths.EnsureRoot();
                File.WriteAllText(_log, "");
                _stage = 1;
            }
            if (t >= _nextLog)
            {
                _nextLog = Math.Floor(t) + 1;
                var dialog = DialogHost.IsOpen ? "open" : "closed";
                File.AppendAllText(_log, FormattableString.Invariant(
                    $"t={t:F1} frames={w._frames} draws={w._draws} hostTime={w._host.Time:F2} dialog={dialog} hr={w._host.State.Ecg.HeartRate:F0}{Environment.NewLine}"));
            }
            if (_stage == 1 && t >= 3) { _stage = 2; w._host.OnSmartKey(SmartKey.Menu); }
            if (_stage == 2 && t >= 8) { _stage = 3; CloseDialogs(); }
            if (_stage == 3 && t >= 9) { _stage = 4; w.OpenParameterSetup("hr"); }
            if (_stage == 4 && t >= 13) { _stage = 5; CloseDialogs(); }
            if (_stage == 5 && t >= 15) { _stage = 6; w.Close(); }
        }

        private void CloseDialogs()
        {
            foreach (var popup in Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(w.Content.XamlRoot))
                if (popup.Child is Microsoft.UI.Xaml.Controls.ContentDialog d) d.Hide();
        }
    }

    private void MonitorCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        var w = (float)sender.ActualWidth;
        var h = (float)sender.ActualHeight;
        if (w <= 0 || h <= 0) return;

        var scale = Math.Min(w / MonitorRenderer.DesignWidth, h / MonitorRenderer.DesignHeight);
        var ox = (w - MonitorRenderer.DesignWidth * scale) / 2f;
        var oy = (h - MonitorRenderer.DesignHeight * scale) / 2f;
        _designToScreen = Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(ox, oy);

        _draws++;
        var ds = args.DrawingSession;
        ds.Transform = _designToScreen;
        _host.Renderer.Draw(ds, _host.State, DateTime.Now, _host.Time);

        // CanvasControl removes its own CompositionTarget.Rendering hook after each Draw, and an Invalidate
        // issued from our Rendering handler only takes effect a frame later: without re-arming it here the
        // monitor would draw on every other refresh (30 fps on a 60 Hz display).
        sender.Invalidate();
    }

    private Vector2 ToDesign(PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(MonitorCanvas).Position;
        Matrix3x2.Invert(_designToScreen, out var inv);
        return Vector2.Transform(new Vector2((float)p.X, (float)p.Y), inv);
    }

    private void MonitorCanvas_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var p = ToDesign(e);
        var settings = _host.State.Settings;
        if (settings.PrivacyMode)
        {
            _host.Renderer.PressedKey = null;
            _pressedParameter = null;
            return;
        }
        _host.Renderer.PressedKey = _host.Renderer.HitTestSmartKey(p);
        _pressedParameter = _host.Renderer.PressedKey == null && !settings.Standby ? _host.Renderer.HitTestParameter(p) : null;
        MonitorCanvas.CapturePointer(e.Pointer);
    }

    private void MonitorCanvas_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_host.State.Settings.PrivacyMode)
        {
            // Like IntelliVue, any touch ends privacy mode (the hidden keys must not act).
            _host.OnSmartKey(SmartKey.PrivacyMode);
            return;
        }
        var p = ToDesign(e);
        var key = _host.Renderer.HitTestSmartKey(p);
        var pressed = _host.Renderer.PressedKey;
        var parameter = _pressedParameter;
        _host.Renderer.PressedKey = null;
        _pressedParameter = null;
        MonitorCanvas.ReleasePointerCapture(e.Pointer);

        if (key != null && key == pressed)
        {
            _host.OnSmartKey(key.Value);
        }
        else if (parameter != null && !_host.State.Settings.Standby && parameter == _host.Renderer.HitTestParameter(p))
        {
            OpenParameterSetup(parameter);
        }
    }

    private void MonitorCanvas_PointerCanceled(object sender, PointerRoutedEventArgs e)
    {
        _host.Renderer.PressedKey = null;
        _pressedParameter = null;
    }

    private void OpenSetup(string? section)
    {
        if (_host.Prefs == null || DialogHost.IsOpen) return;
        _ = new MainSetupDialog(_host.State, _host.Prefs, _callbacks, section).ShowModalAsync();
    }

    private void OpenParameterSetup(string key)
    {
        if (_host.Prefs == null || DialogHost.IsOpen) return;
        _ = new ParameterSetupDialog(_host.State, _host.Prefs, key, _callbacks).ShowModalAsync();
    }

    private void OpenTrafficLog() => TrafficLogWindow.ShowOrActivate(_host.TrafficLog, _host.DescribeServer);

    private void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.F11 when !_options.Kiosk:
                SetFullScreen(!IsFullScreen);
                e.Handled = true;
                break;
            case VirtualKey.Escape when IsFullScreen && !_options.Kiosk:
                SetFullScreen(false);
                e.Handled = true;
                break;
            case VirtualKey.F:
                _host.ToggleFreeze();
                e.Handled = true;
                break;
        }
    }

    public bool IsFullScreen => AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;

    public void SetFullScreen(bool fullScreen)
    {
        if (fullScreen == IsFullScreen) return;
        AppWindow.SetPresenter(fullScreen ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Overlapped);
    }

    private void ConfigureWindow()
    {
        try
        {
            var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            if (File.Exists(icon)) AppWindow.SetIcon(icon);

            // Portrait window at the concept's aspect, as tall as the work area allows.
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            var height = (int)(area.Height * 0.94);
            var width = (int)(height * MonitorRenderer.DesignWidth / MonitorRenderer.DesignHeight);
            if (width > area.Width)
            {
                width = (int)(area.Width * 0.94);
                height = (int)(width * MonitorRenderer.DesignHeight / MonitorRenderer.DesignWidth);
            }
            var x = area.X + (area.Width - width) / 2;
            var y = area.Y + (area.Height - height) / 2;
            AppWindow.MoveAndResize(new RectInt32(x, y, width, height));

            if (_options.Kiosk && AppWindow.Presenter is OverlappedPresenter op)
            {
                op.IsAlwaysOnTop = true;
            }
            if (_options.FullScreen) AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        }
        catch
        {
            // Window placement is cosmetic; never fail startup over it.
        }
    }
}
