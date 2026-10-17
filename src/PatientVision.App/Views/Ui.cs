using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using PatientVision.App.ViewModels;

namespace PatientVision.App.Views;

/// <summary>x:Bind helper functions of the setup templates (no converters needed).</summary>
public static class Ui
{
    public static Visibility ShowIf(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Edited values are drawn in the monitor's cyan until they are applied.</summary>
    public static Brush ValueBrush(bool dirty) => dirty ? MonitorDialogTheme.Cyan : MonitorDialogTheme.Text;

    public static Brush ToneBrush(InfoTone tone) => tone switch
    {
        InfoTone.Secondary => MonitorDialogTheme.TextSecondary,
        InfoTone.Accent => MonitorDialogTheme.Cyan,
        InfoTone.Warning => MonitorDialogTheme.Warning,
        _ => MonitorDialogTheme.Text,
    };
}
