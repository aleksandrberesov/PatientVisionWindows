using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PatientVision.App.Services;
using PatientVision.App.ViewModels;
using PatientVision.Core.Domain;
using PatientVision.Core.Localization;

namespace PatientVision.App.Views;

/// <summary>
/// Main Setup, opened from the Menu SmartKey: <c>await new MainSetupDialog(state, prefs, callbacks).ShowModalAsync()</c>.
/// OK applies and closes, Apply applies and stays, Cancel (or Esc) discards un-applied edits. Applied
/// settings are persisted through <see cref="AppPrefs.SaveFrom"/>.
/// </summary>
public sealed partial class MainSetupDialog : ContentDialog
{
    /// <summary>Below this dialog width the section list becomes a tab strip above the page.</summary>
    private const double WideLayoutMinWidth = 760;

    private readonly MonitorState _state;
    private readonly AppPrefs _prefs;
    private readonly SetupCallbacks _callbacks;
    private readonly DispatcherQueueTimer _refreshTimer;
    private bool? _wide;
    private bool _syncingNav;

    public MainSetupDialog(MonitorState state, AppPrefs prefs, SetupCallbacks callbacks, string? initialSection = null)
    {
        _state = state;
        _prefs = prefs;
        _callbacks = callbacks;
        Vm = CreateViewModel(initialSection);

        InitializeComponent();
        MonitorDialogTheme.ApplyChrome(this);
        XamlRoot = App.MainWindow?.Content?.XamlRoot;
        DialogHost.FitToWindow(this, RootPanel, 1100, 1400);
        ApplyTexts();

        RootPanel.SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);

        // Live lines (server status, NBP) refresh while the dialog is up.
        _refreshTimer = DispatcherQueue.CreateTimer();
        _refreshTimer.Interval = TimeSpan.FromSeconds(1);
        _refreshTimer.Tick += (_, _) => Vm.RefreshLive();
        Opened += (_, _) =>
        {
            SyncNavSelection();
            _refreshTimer.Start();
        };
        Closed += (_, _) => _refreshTimer.Stop();
    }

    public MainSetupViewModel Vm { get; private set; }

    /// <summary>True once the user applied changes (OK or Apply), even if the dialog was then cancelled.</summary>
    public bool Applied { get; private set; }

    /// <summary>Shows the dialog over the monitor window; ignored while another setup dialog is open.</summary>
    public Task<ContentDialogResult> ShowModalAsync() => DialogHost.ShowAsync(this);

    private MainSetupViewModel CreateViewModel(string? section)
    {
        var vm = new MainSetupViewModel(_state, _prefs, _callbacks, section);
        vm.LanguageApplied += OnLanguageApplied;
        return vm;
    }

    private void ApplyTexts()
    {
        CancelButton.Content = Strings.S("common_cancel", "Cancel");
        ApplyButton.Content = Strings.S("common_apply", "Apply");
        OkButton.Content = Strings.S("common_ok", "OK");
        SectionText.Text = "•  " + Vm.SelectedSection.Title;
    }

    private void ApplyLayout(double width)
    {
        var wide = width >= WideLayoutMinWidth;
        if (_wide == wide) return;
        _wide = wide;

        if (wide)
        {
            Grid.SetRow(NavList, 2);
            Grid.SetColumnSpan(NavList, 1);
            NavList.Width = 220;
            NavList.Padding = new Thickness(8, 10, 8, 10);
            NavList.ItemsPanel = (ItemsPanelTemplate)Resources["NavVerticalPanel"];
            ScrollViewer.SetHorizontalScrollMode(NavList, ScrollMode.Disabled);
            ScrollViewer.SetHorizontalScrollBarVisibility(NavList, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollMode(NavList, ScrollMode.Enabled);
            ScrollViewer.SetVerticalScrollBarVisibility(NavList, ScrollBarVisibility.Auto);
            Grid.SetColumn(PageScroller, 1);
            Grid.SetColumnSpan(PageScroller, 1);
        }
        else
        {
            Grid.SetRow(NavList, 1);
            Grid.SetColumnSpan(NavList, 2);
            NavList.Width = double.NaN;
            NavList.Padding = new Thickness(8, 6, 8, 6);
            NavList.ItemsPanel = (ItemsPanelTemplate)Resources["NavHorizontalPanel"];
            ScrollViewer.SetVerticalScrollMode(NavList, ScrollMode.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(NavList, ScrollBarVisibility.Disabled);
            ScrollViewer.SetHorizontalScrollMode(NavList, ScrollMode.Enabled);
            ScrollViewer.SetHorizontalScrollBarVisibility(NavList, ScrollBarVisibility.Hidden);
            Grid.SetColumn(PageScroller, 0);
            Grid.SetColumnSpan(PageScroller, 2);
        }
        if (NavList.SelectedItem is { } selected) NavList.ScrollIntoView(selected);
    }

    private void SyncNavSelection()
    {
        _syncingNav = true;
        NavList.SelectedItem = Vm.SelectedSection;
        _syncingNav = false;
        NavList.ScrollIntoView(Vm.SelectedSection);
    }

    private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingNav || NavList.SelectedItem is not SetupSection section) return;
        Vm.SelectedSection = section;
        SectionText.Text = "•  " + section.Title;
        PageScroller.ChangeView(null, 0, null, true);
    }

    /// <summary>Opens a section programmatically (also used to show the first invalid entry).</summary>
    public void SelectSection(string id)
    {
        var section = Vm.Sections.FirstOrDefault(s => s.Id == id);
        if (section is null) return;
        Vm.SelectedSection = section;
        SectionText.Text = "•  " + section.Title;
        SyncNavSelection();
    }

    private bool TryApply()
    {
        if (Vm.Apply())
        {
            Applied = true;
            return true;
        }
        if (Vm.FirstInvalidSection is { } bad && bad != Vm.SelectedSection)
        {
            var message = Vm.Message;
            var isError = Vm.IsMessageError;
            SelectSection(bad.Id);
            Vm.SetMessage(message, isError);
        }
        return false;
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        if (TryApply()) Hide();
    }

    private void ApplyButton_Click(object sender, RoutedEventArgs e) => TryApply();

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Hide();

    /// <summary>The language changed: rebuild the view model (all captions come from it) on the same page.</summary>
    private void OnLanguageApplied()
    {
        var section = Vm.SelectedSection.Id;
        var message = Strings.S("setup_msg_applied", "Changes applied.");
        Vm.LanguageApplied -= OnLanguageApplied;
        Vm = CreateViewModel(section);
        Vm.SetMessage(message);
        Bindings.Update();
        ApplyTexts();
        SyncNavSelection();
    }
}
