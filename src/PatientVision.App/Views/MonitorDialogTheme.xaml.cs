using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PatientVision.App.ViewModels;
using Windows.UI;

namespace PatientVision.App.Views;

/// <summary>
/// Shared look of the secondary UI (see MonitorDialogTheme.xaml). Also exposes the palette to code;
/// the brushes are created on first use, which is always on the UI thread.
/// </summary>
public sealed partial class MonitorDialogTheme : ResourceDictionary
{
    public static readonly Color BackgroundColor = Rgb(0x2A, 0x3B, 0x40);
    public static readonly Color HeaderColor = Rgb(0x52, 0x65, 0x70);
    public static readonly Color TextColor = Rgb(0xD7, 0xE2, 0xEA);
    public static readonly Color TextSecondaryColor = Rgb(0x8F, 0xA3, 0xB7);
    public static readonly Color CyanColor = Rgb(0x19, 0xF5, 0xF5);
    public static readonly Color BlueColor = Rgb(0x58, 0xB8, 0xFF);
    public static readonly Color WarningColor = Rgb(0xFF, 0xD5, 0x4F);
    public static readonly Color ErrorColor = Rgb(0xFF, 0x7A, 0x7A);
    public static readonly Color FieldBorderColor = Rgb(0x5A, 0x6E, 0x78);
    public static readonly Color ReceivedColor = Rgb(0x6C, 0xE0, 0x8A);

    /// <summary>Bundled Roboto (Apache-2.0, also the Android system font) with a Segoe UI fallback.</summary>
    public const string FontSource = "ms-appx:///Assets/Fonts/Roboto-Regular.ttf#Roboto, Segoe UI";

    private static SolidColorBrush? _text;
    private static SolidColorBrush? _textSecondary;
    private static SolidColorBrush? _cyan;
    private static SolidColorBrush? _warning;
    private static SolidColorBrush? _error;
    private static SolidColorBrush? _fieldBorder;

    public MonitorDialogTheme()
    {
        InitializeComponent();
    }

    public static SolidColorBrush Text => _text ??= new SolidColorBrush(TextColor);

    public static SolidColorBrush TextSecondary => _textSecondary ??= new SolidColorBrush(TextSecondaryColor);

    public static SolidColorBrush Cyan => _cyan ??= new SolidColorBrush(CyanColor);

    public static SolidColorBrush Warning => _warning ??= new SolidColorBrush(WarningColor);

    public static SolidColorBrush Error => _error ??= new SolidColorBrush(ErrorColor);

    public static SolidColorBrush FieldBorder => _fieldBorder ??= new SolidColorBrush(FieldBorderColor);

    /// <summary>Applies the dialog chrome colours and font to a ContentDialog (attributes on the XAML root
    /// cannot reference the dialog's own merged resources, so this runs from the constructor).</summary>
    public static void ApplyChrome(ContentDialog dialog)
    {
        dialog.RequestedTheme = ElementTheme.Dark;
        dialog.Background = new SolidColorBrush(BackgroundColor);
        dialog.Foreground = Text;
        dialog.BorderBrush = new SolidColorBrush(HeaderColor);
        dialog.BorderThickness = new Thickness(1);
        dialog.CornerRadius = new CornerRadius(8);
        dialog.Padding = new Thickness(0);
        dialog.FontFamily = new FontFamily(FontSource);
    }

    private static Color Rgb(byte r, byte g, byte b) => ColorHelper.FromArgb(0xFF, r, g, b);
}

/// <summary>Picks the row template of a setup item by its type.</summary>
public sealed partial class SetupItemTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Number { get; set; }
    public DataTemplate? Slider { get; set; }
    public DataTemplate? Choice { get; set; }
    public DataTemplate? Text { get; set; }
    public DataTemplate? Toggle { get; set; }
    public DataTemplate? Limit { get; set; }
    public DataTemplate? Action { get; set; }
    public DataTemplate? Info { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item switch
    {
        SliderField => Slider,
        NumberField => Number,
        ChoiceField => Choice,
        TextField => Text,
        ToggleField => Toggle,
        LimitField => Limit,
        ActionItem => Action,
        InfoItem => Info,
        _ => null,
    };

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
