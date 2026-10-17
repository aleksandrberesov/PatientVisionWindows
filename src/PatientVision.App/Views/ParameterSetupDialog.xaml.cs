using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PatientVision.App.Services;
using PatientVision.App.ViewModels;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;

namespace PatientVision.App.Views;

/// <summary>
/// Quick setup opened by tapping a numeric block ("hr", "spo2", "abp", "cvp", "pap", "paw", "flow", "co2",
/// "cco", "nbp", "temp", "svo2"): <c>await new ParameterSetupDialog(state, prefs, key, callbacks).ShowModalAsync()</c>.
/// OK applies the limits / values (and persists them), Cancel discards. NBP Start/Stop acts immediately.
/// </summary>
public sealed partial class ParameterSetupDialog : ContentDialog
{
    private readonly DispatcherQueueTimer _refreshTimer;

    public ParameterSetupDialog(MonitorState state, AppPrefs prefs, string parameterKey, SetupCallbacks callbacks)
    {
        Vm = new ParameterSetupViewModel(state, prefs, parameterKey, callbacks);
        InitializeComponent();
        MonitorDialogTheme.ApplyChrome(this);
        XamlRoot = App.MainWindow?.Content?.XamlRoot;
        DialogHost.FitToWindow(this, RootPanel, 640, 1400, fillHeight: false);
        CancelButton.Content = Strings.S("common_cancel", "Cancel");
        OkButton.Content = Strings.S("common_ok", "OK");

        _refreshTimer = DispatcherQueue.CreateTimer();
        _refreshTimer.Interval = TimeSpan.FromSeconds(1);
        _refreshTimer.Tick += (_, _) => Vm.RefreshLive();
        Opened += (_, _) => _refreshTimer.Start();
        Closed += (_, _) => _refreshTimer.Stop();
    }

    public ParameterSetupViewModel Vm { get; }

    /// <summary>True when OK applied the edits.</summary>
    public bool Applied { get; private set; }

    /// <summary>Shows the dialog over the monitor window; ignored while another setup dialog is open.</summary>
    public Task<ContentDialogResult> ShowModalAsync() => DialogHost.ShowAsync(this);

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Vm.Apply()) return;
        Applied = true;
        Hide();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Hide();
}
