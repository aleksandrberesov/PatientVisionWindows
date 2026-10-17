using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PatientVision.App.Views;

/// <summary>
/// Shows the setup dialogs over the monitor window. Only one ContentDialog can be open per XamlRoot, so a
/// request while one is open is ignored instead of throwing. Unpackaged WinUI 3 needs the XamlRoot set
/// explicitly (App.MainWindow.Content.XamlRoot). The dialog root is sized to the window, so long pages
/// scroll inside the dialog on a small portrait window or a tablet.
/// </summary>
public static class DialogHost
{
    private static ContentDialog? _open;

    /// <summary>True while a setup dialog is shown.</summary>
    public static bool IsOpen => _open is not null;

    public static async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        if (_open is not null) return ContentDialogResult.None;
        dialog.XamlRoot ??= App.MainWindow?.Content?.XamlRoot;
        if (dialog.XamlRoot is null) return ContentDialogResult.None;

        _open = dialog;
        try
        {
            return await dialog.ShowAsync();
        }
        catch (Exception)
        {
            // Another ContentDialog (not ours) is already open on this root.
            return ContentDialogResult.None;
        }
        finally
        {
            _open = null;
        }
    }

    /// <summary>Keeps <paramref name="root"/> sized to the dialog's window (minus a margin), up to the given maximum.
    /// With <paramref name="fillHeight"/> false the height follows the content and is only capped.</summary>
    public static void FitToWindow(ContentDialog dialog, FrameworkElement root, double maxWidth, double maxHeight, bool fillHeight = true)
    {
        void Fit()
        {
            var xamlRoot = dialog.XamlRoot;
            if (xamlRoot is null) return;
            var size = xamlRoot.Size;
            root.Width = Math.Max(300, Math.Min(maxWidth, size.Width - 24));
            var height = Math.Max(240, Math.Min(maxHeight, size.Height - 24));
            if (fillHeight) root.Height = height;
            else root.MaxHeight = height;
        }

        void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => Fit();

        dialog.Opened += (_, _) =>
        {
            Fit();
            if (dialog.XamlRoot is { } r) r.Changed += OnRootChanged;
        };
        dialog.Closed += (_, _) =>
        {
            if (dialog.XamlRoot is { } r) r.Changed -= OnRootChanged;
        };
        if (dialog.XamlRoot is not null) Fit();
    }
}
