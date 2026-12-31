using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VoicemeeterOsdProgram.Options;

namespace VoicemeeterOsdProgram.UiControls.Settings;

public partial class PopupColorPickerView : UserControl
{
    private readonly string themeColor;
    private bool syncing;
    private bool useTheme;
    private string selectedHex;

    public event EventHandler AcceptRequested;
    public event EventHandler CancelRequested;
    public event EventHandler DragRequested;

    public string SelectedColor => useTheme ? OsdOptions.ThemeColor : selectedHex;

    public PopupColorPickerView(string title, string effective, string themeColor, bool currentUsesTheme)
    {
        syncing = true;
        this.themeColor = themeColor;
        InitializeComponent();
        TitleText.Text = title;
        CurrentSwatch.Background = BrushFor(effective);
        foreach (var color in new[] { "#FFFFFF", "#000000", "#E1E5E8", "#526574", "#70C399", "#9ED8F4", "#68E6F8", "#296D72",
                                      "#E8B15F", "#F8634D", "#B34131", "#F48FB1", "#A995F5", "#296FFD", "#1BAA85", "#D5B58D" })
        {
            var sample = new Border { Background = BrushFor(color), Width = 25, Height = 20, CornerRadius = new CornerRadius(2) };
            var button = new Button { Content = sample, Margin = new Thickness(2), Padding = new Thickness(3), BorderBrush = BrushFor("#678195"), ToolTip = color };
            AutomationProperties.SetName(button, $"Preset {color}");
            button.Click += (_, _) => SelectColor(color, false);
            Palette.Children.Add(button);
        }
        syncing = false;
        SelectColor(effective, currentUsesTheme);
    }

    private static SolidColorBrush BrushFor(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

    internal static bool TryNormalizeHex(string input, out string normalized)
    {
        normalized = input?.Trim() ?? "";
        if (normalized.Length == 6) normalized = "#" + normalized;
        if (normalized.Length != 7 || normalized[0] != '#') return false;
        foreach (char c in normalized.AsSpan(1))
            if (!Uri.IsHexDigit(c)) return false;
        normalized = normalized.ToUpperInvariant();
        return true;
    }

    private void SelectColor(string hex, bool theme)
    {
        syncing = true;
        var color = (Color)ColorConverter.ConvertFromString(hex);
        RedSlider.Value = color.R;
        GreenSlider.Value = color.G;
        BlueSlider.Value = color.B;
        HexInput.Text = hex;
        SetValidColor(hex, theme);
        syncing = false;
    }

    private void SetValidColor(string hex, bool theme)
    {
        selectedHex = hex;
        useTheme = theme;
        SelectedSwatch.Background = BrushFor(hex);
        ThemeIndicator.Text = theme ? "Theme" : "";
        ValidationText.Visibility = Visibility.Collapsed;
        ApplyButton.IsEnabled = true;
    }

    private void OnHexChanged(object sender, TextChangedEventArgs e)
    {
        if (syncing) return;
        if (!TryNormalizeHex(HexInput.Text, out string hex))
        {
            ValidationText.Visibility = Visibility.Visible;
            ApplyButton.IsEnabled = false;
            ThemeIndicator.Text = "";
            return;
        }
        syncing = true;
        var color = (Color)ColorConverter.ConvertFromString(hex);
        RedSlider.Value = color.R; GreenSlider.Value = color.G; BlueSlider.Value = color.B;
        SetValidColor(hex, false);
        syncing = false;
    }

    private void OnRgbChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (syncing) return;
        string hex = $"#{(int)RedSlider.Value:X2}{(int)GreenSlider.Value:X2}{(int)BlueSlider.Value:X2}";
        syncing = true;
        HexInput.Text = hex;
        SetValidColor(hex, false);
        syncing = false;
    }

    private void OnThemeDefault(object sender, RoutedEventArgs e) => SelectColor(themeColor, true);
    private void OnApply(object sender, RoutedEventArgs e) { if (ApplyButton.IsEnabled) AcceptRequested?.Invoke(this, EventArgs.Empty); }
    private void OnCancel(object sender, RoutedEventArgs e) => CancelRequested?.Invoke(this, EventArgs.Empty);
    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && (source is Button || FindButton(source))) return;
        if (e.LeftButton == MouseButtonState.Pressed) DragRequested?.Invoke(this, EventArgs.Empty);
    }
    private static bool FindButton(DependencyObject source)
    {
        for (DependencyObject node = source; node is not null;)
        {
            if (node is Button) return true;
            node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }
        return false;
    }
}
