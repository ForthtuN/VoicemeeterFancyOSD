using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.ComponentModel;
using VoicemeeterOsdProgram.Types;
using VoicemeeterOsdProgram.UiControls.OSD.Strip;
using VoicemeeterOsdProgram.UiControls.OSD;
using VoicemeeterOsdProgram.Options;

namespace VoicemeeterOsdProgram.UiControls.Settings;

/// <summary>
/// Interaction logic for Osd.xaml
/// </summary>
public partial class Osd : UserControl
{
    public Osd()
    {
        InitializeComponent();
        HdrOpaqueRendererOption.IsEnabled = System.Environment.Is64BitProcess;
        PopupThemeSelect.ItemsSource = Enum.GetValues<PopupTheme>();
        PopupCornersSelect.ItemsSource = Enum.GetValues<PopupCorners>();
        DataContext = OptionsStorage.Osd;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        RefreshColorPickers();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        OptionsStorage.Osd.PropertyChanged -= OnAppearanceChanged;
        OptionsStorage.Osd.PropertyChanged += OnAppearanceChanged;
        RefreshColorPickers();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => OptionsStorage.Osd.PropertyChanged -= OnAppearanceChanged;

    private void OnAppearanceChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(OsdOptions.PopupTheme) or nameof(OsdOptions.PopupOutlineColor) or nameof(OsdOptions.PopupFaderColor))
            RefreshColorPickers();
    }

    private void RefreshColorPickers()
    {
        var settings = OptionsStorage.Osd;
        void Update(Border swatch, TextBlock text, string effective, string configured)
        {
            swatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(effective));
            text.Text = configured == OsdOptions.ThemeColor ? $"{effective} (Theme)" : effective;
        }
        Update(OutlineColorSwatch, OutlineColorText, PopupAppearance.EffectiveOutlineColor(settings), settings.PopupOutlineColor);
        Update(FaderColorSwatch, FaderColorText, PopupAppearance.EffectiveFaderColor(settings), settings.PopupFaderColor);
    }

    private readonly PopupColorPicker colorPicker = new();

    private string PickColor(string title, string effective, string themeColor, bool currentUsesTheme) => colorPicker.Pick(Window.GetWindow(this), title, effective, themeColor, currentUsesTheme);

    private void OnPickOutline(object sender, RoutedEventArgs e)
    {
        var settings = OptionsStorage.Osd;
        var color = PickColor("Outline color", PopupAppearance.EffectiveOutlineColor(settings), PopupAppearance.DefaultOutlineColor(settings.PopupTheme), settings.PopupOutlineColor == OsdOptions.ThemeColor);
        if (color is not null) settings.PopupOutlineColor = color;
    }

    private void OnPickFader(object sender, RoutedEventArgs e)
    {
        var settings = OptionsStorage.Osd;
        var color = PickColor("Fader color", PopupAppearance.EffectiveFaderColor(settings), PopupAppearance.DefaultFaderColor(settings.PopupTheme), settings.PopupFaderColor == OsdOptions.ThemeColor);
        if (color is not null) settings.PopupFaderColor = color;
    }

    private void OnResetOutline(object sender, RoutedEventArgs e) => OptionsStorage.Osd.PopupOutlineColor = OsdOptions.ThemeColor;
    private void OnResetFader(object sender, RoutedEventArgs e) => OptionsStorage.Osd.PopupFaderColor = OsdOptions.ThemeColor;

    private void OnPreviewPopup(object sender, RoutedEventArgs e)
    {
        var preview = new Window
        {
            Title = "Volume popup preview",
            Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Background = new SolidColorBrush(Color.FromRgb(96, 101, 109))
        };
        var settings = OptionsStorage.Osd;
        var snapshot = new OsdOptions
        {
            PopupTheme = settings.PopupTheme, PopupCorners = settings.PopupCorners,
            PopupOutlineColor = settings.PopupOutlineColor, PopupFaderColor = settings.PopupFaderColor,
            BackgroundOpacity = settings.BackgroundOpacity, BorderThickness = settings.BorderThickness, Scale = settings.Scale
        };
        var popup = CreatePreviewPopup(snapshot);
        popup.Margin = new Thickness(18);
        preview.Content = popup;
        preview.ShowDialog();
    }

    internal static OsdControl CreatePreviewPopup(OsdOptions options)
    {
        var popup = new OsdControl(options) { IsHitTestVisible = false };
        popup.MaxW = 700; popup.MaxH = 500; popup.Scale = options.Scale;
        foreach (var (label, value) in new[] { ("Game", -12d), ("Chat", 0d), ("Music", 3d) })
        {
            var strip = new StripControl { IsAnimationsEnabled = () => false };
            strip.StripLabel.Text = label;
            strip.LimiterCont.Visibility = Visibility.Collapsed;
            strip.FaderCont.SetDisplayedValue(value, false);
            var mute = new ButtonContainer();
            mute.Btn.SetResourceReference(StyleProperty, "MuteBtnStyle");
            mute.Btn.SetCurrentValue(OutlineTglBtn.StateProperty, label == "Chat" ? 1u : 0u);
            strip.ControlBtnsContainer.Children.Add(mute);
            popup.MainContent.Children.Add(strip);
        }
        return popup;
    }
}
