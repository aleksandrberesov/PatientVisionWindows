using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace PatientVision.App.Views;

/// <summary>
/// Two-child row of the setup dialogs: caption (first child) and editor (second child) side by side when
/// the editor leaves at least <see cref="MinLabelWidth"/> for the caption, otherwise stacked (caption above,
/// editor below, left-aligned) - so the same templates fit a 380 px portrait window and a landscape tablet.
/// With <see cref="StretchEditor"/> the editor takes the remaining width (read-only text rows).
/// </summary>
public sealed partial class FieldRow : Panel
{
    private const double Spacing = 16;
    private const double StackGap = 4;
    private bool _stacked;
    private double _labelWidth;

    public double MinLabelWidth { get; set; } = 120;

    public bool StretchEditor { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var label = Child(0);
        var editor = Child(1);
        var width = double.IsInfinity(availableSize.Width) ? 1e6 : availableSize.Width;
        var unbounded = new Size(double.PositiveInfinity, double.PositiveInfinity);

        if (label is null || label.Visibility == Visibility.Collapsed)
        {
            _stacked = false;
            _labelWidth = 0;
            label?.Measure(new Size(0, 0));
            editor?.Measure(new Size(width, double.PositiveInfinity));
            return editor?.DesiredSize ?? new Size(0, 0);
        }

        if (editor is null || editor.Visibility == Visibility.Collapsed)
        {
            _stacked = false;
            _labelWidth = width;
            label.Measure(new Size(width, double.PositiveInfinity));
            editor?.Measure(new Size(0, 0));
            return label.DesiredSize;
        }

        if (StretchEditor)
        {
            _stacked = false;
            // A common caption column (a third of the row) keeps the values of consecutive rows aligned;
            // only a longer caption widens it, up to half the row.
            label.Measure(unbounded);
            _labelWidth = Math.Min(Math.Max(label.DesiredSize.Width, width * 0.34), width * 0.5);
            label.Measure(new Size(_labelWidth, double.PositiveInfinity));
            editor.Measure(new Size(Math.Max(0, width - _labelWidth - Spacing), double.PositiveInfinity));
            return new Size(width, Math.Max(label.DesiredSize.Height, editor.DesiredSize.Height));
        }

        editor.Measure(new Size(width, double.PositiveInfinity));
        var room = width - editor.DesiredSize.Width - Spacing;
        _stacked = room < MinLabelWidth;
        if (_stacked)
        {
            _labelWidth = width;
            label.Measure(new Size(width, double.PositiveInfinity));
            return new Size(Math.Max(label.DesiredSize.Width, editor.DesiredSize.Width),
                label.DesiredSize.Height + StackGap + editor.DesiredSize.Height);
        }

        _labelWidth = room;
        label.Measure(new Size(room, double.PositiveInfinity));
        // Desired width is the content (a left-aligned row keeps caption and editor together); a stretched
        // row is arranged at full width and pushes the editor to the right edge.
        return new Size(Math.Min(width, label.DesiredSize.Width + Spacing + editor.DesiredSize.Width),
            Math.Max(label.DesiredSize.Height, editor.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var label = Child(0);
        var editor = Child(1);
        if (label is null || label.Visibility == Visibility.Collapsed)
        {
            label?.Arrange(new Rect(0, 0, 0, 0));
            editor?.Arrange(new Rect(0, 0, StretchEditor ? finalSize.Width : editor.DesiredSize.Width, finalSize.Height));
            return finalSize;
        }
        if (editor is null || editor.Visibility == Visibility.Collapsed)
        {
            label.Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));
            editor?.Arrange(new Rect(0, 0, 0, 0));
            return finalSize;
        }

        if (_stacked)
        {
            var lh = label.DesiredSize.Height;
            label.Arrange(new Rect(0, 0, finalSize.Width, lh));
            editor.Arrange(new Rect(0, lh + StackGap, editor.DesiredSize.Width, editor.DesiredSize.Height));
            return finalSize;
        }

        var h = finalSize.Height;
        var labelH = label.DesiredSize.Height;
        if (!StretchEditor) _labelWidth = Math.Max(0, finalSize.Width - editor.DesiredSize.Width - Spacing);
        label.Arrange(new Rect(0, (h - labelH) / 2, _labelWidth, labelH));
        var editorH = editor.DesiredSize.Height;
        if (StretchEditor)
        {
            var x = _labelWidth + Spacing;
            editor.Arrange(new Rect(x, (h - editorH) / 2, Math.Max(0, finalSize.Width - x), editorH));
        }
        else
        {
            var w = editor.DesiredSize.Width;
            editor.Arrange(new Rect(finalSize.Width - w, (h - editorH) / 2, w, editorH));
        }
        return finalSize;
    }

    private UIElement? Child(int index) => Children.Count > index ? Children[index] : null;
}
