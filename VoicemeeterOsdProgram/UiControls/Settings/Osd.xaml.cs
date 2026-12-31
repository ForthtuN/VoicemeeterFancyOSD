using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.ComponentModel;
using VoicemeeterOsdProgram.Types;
using VoicemeeterOsdProgram.UiControls.OSD.Strip;
using VoicemeeterOsdProgram.UiControls.OSD;
using VoicemeeterOsdProgram.Options;

namespace VoicemeeterOsdProgram.UiControls.Settings;

public partial class Osd : UserControl
{
    private sealed record ThemeChoice(PopupTheme Theme, string Label);
    private const int DefaultPreviewChannelCount = 3;
    private static readonly (string Label, double Value)[] PreviewChannels =
    {
        ("Game", -12), ("Chat", 0), ("Music", 3), ("Mic", -6),
        ("Aux", -18), ("VAIO", -3), ("B1", -9), ("B2", -15)
    };
    private readonly OsdOptions previewOptions = new();
    private OsdControl inlinePopup;
    private bool syncingTheme;
    private readonly PopupColorPicker colorPicker = new();

    public Osd()
    {
        InitializeComponent();
        HdrOpaqueRendererOption.IsEnabled = Environment.Is64BitProcess;
        PopupThemeSelect.ItemsSource = new[]
        {
            new ThemeChoice(PopupTheme.Original, "Standard"),
            new ThemeChoice(PopupTheme.Black, "Dark"),
            new ThemeChoice(PopupTheme.White, "White"),
            new ThemeChoice(PopupTheme.GtaVI, "GTA VI")
        };
        PopupCornersSelect.ItemsSource = Enum.GetValues<PopupCorners>();
        FaderStyleSelect.ItemsSource = Enum.GetValues<PopupFaderStyle>();
        IconStyleSelect.ItemsSource = Enum.GetValues<PopupIconStyle>();
        PreviewChannelCountSelect.ItemsSource = Enumerable.Range(1, PreviewChannels.Length);
        PreviewChannelCountSelect.SelectedItem = DefaultPreviewChannelCount;
        DataContext = OptionsStorage.Osd;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        RefreshAppearance();
        RefreshPresets();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        OptionsStorage.Osd.PropertyChanged -= OnAppearanceChanged;
        OptionsStorage.Osd.PropertyChanged += OnAppearanceChanged;
        if (inlinePopup is null)
        {
            inlinePopup = CreatePreviewPopup(previewOptions, channelCount: SelectedPreviewChannelCount);
            inlinePopup.MaxW = 420;
            inlinePopup.MaxH = 230;
            InlinePreview.Content = inlinePopup;
        }
        RefreshAppearance();
        RefreshPresets();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => OptionsStorage.Osd.PropertyChanged -= OnAppearanceChanged;

    private void OnAppearanceChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OsdOptions.PopupPresets)) RefreshPresets();
        else if (e.PropertyName is nameof(OsdOptions.PopupTheme) or nameof(OsdOptions.PopupCorners) or
            nameof(OsdOptions.PopupOutlineColor) or nameof(OsdOptions.PopupFaderColor) or nameof(OsdOptions.PopupBackgroundColor) or
            nameof(OsdOptions.PopupFaderStyle) or nameof(OsdOptions.PopupIconStyle) or nameof(OsdOptions.Scale) or
            nameof(OsdOptions.BackgroundOpacity) or nameof(OsdOptions.BorderThickness))
            RefreshAppearance();
    }

    private void RefreshAppearance()
    {
        var settings = OptionsStorage.Osd;
        syncingTheme = true;
        try { PopupThemeSelect.SelectedValue = settings.PopupTheme; }
        finally { syncingTheme = false; }

        void Update(Border swatch, TextBlock text, string effective, string configured)
        {
            swatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(effective));
            text.Text = configured == OsdOptions.ThemeColor ? $"{effective} (Theme)" : effective;
        }
        Update(OutlineColorSwatch, OutlineColorText, PopupAppearance.EffectiveOutlineColor(settings), settings.PopupOutlineColor);
        Update(FaderColorSwatch, FaderColorText, PopupAppearance.EffectiveFaderColor(settings), settings.PopupFaderColor);
        bool curated = PopupAppearance.HasCuratedBackground(settings.PopupTheme);
        BackgroundColorSwatch.Background = PopupAppearance.CreateSurfaceBrush(settings, 1);
        BackgroundColorText.Text = curated ? "Curated by theme" : settings.PopupBackgroundColor == OsdOptions.ThemeColor
            ? $"{PopupAppearance.EffectiveBackgroundColor(settings)} (Theme)" : settings.PopupBackgroundColor;
        BackgroundColorControls.IsEnabled = !curated;
        BackgroundLockHint.Visibility = curated ? Visibility.Visible : Visibility.Collapsed;
        ThemeHint.Text = curated ? "Curated backdrop; all styles, size, outline and fader remain adjustable." : "Choose a complete look, then fine-tune colors and styles.";
        PopupPreset.Capture("Preview", settings).Apply(previewOptions);
        if (inlinePopup is not null) inlinePopup.Scale = previewOptions.Scale;
    }

    private void OnThemeSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || syncingTheme || PopupThemeSelect.SelectedValue is not PopupTheme theme) return;
        if (OptionsStorage.Osd.PopupTheme != theme) PopupAppearance.SelectTheme(OptionsStorage.Osd, theme);
    }

    private void OnRestoreTheme(object sender, RoutedEventArgs e) => PopupAppearance.SelectTheme(OptionsStorage.Osd, OptionsStorage.Osd.PopupTheme);

    private string PickColor(string title, string effective, string themeColor, bool currentUsesTheme) =>
        colorPicker.Pick(Window.GetWindow(this), title, effective, themeColor, currentUsesTheme);

    private void OnPickBackground(object sender, RoutedEventArgs e)
    {
        var settings = OptionsStorage.Osd;
        if (PopupAppearance.HasCuratedBackground(settings.PopupTheme)) return;
        var color = PickColor("Background color", PopupAppearance.EffectiveBackgroundColor(settings), PopupAppearance.DefaultBackgroundColor(settings.PopupTheme), settings.PopupBackgroundColor == OsdOptions.ThemeColor);
        if (color is not null) settings.PopupBackgroundColor = color;
    }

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

    private void OnResetBackground(object sender, RoutedEventArgs e) => OptionsStorage.Osd.PopupBackgroundColor = OsdOptions.ThemeColor;
    private void OnResetOutline(object sender, RoutedEventArgs e) => OptionsStorage.Osd.PopupOutlineColor = OsdOptions.ThemeColor;
    private void OnResetFader(object sender, RoutedEventArgs e) => OptionsStorage.Osd.PopupFaderColor = OsdOptions.ThemeColor;

    private void RefreshPresets()
    {
        string selectedName = (PresetSelect.SelectedItem as PopupPreset)?.Name;
        var presets = PopupPresetCodec.Decode(OptionsStorage.Osd.PopupPresets);
        PresetSelect.ItemsSource = presets;
        PresetSelect.SelectedItem = presets.FirstOrDefault(p => p.Name == selectedName);
        if (presets.Length == 0) PresetStatus.Text = "No saved presets yet. Give the current appearance a name.";
        OnPresetSelected(null, null);
    }

    private void OnPresetSelected(object sender, SelectionChangedEventArgs e)
    {
        if (ApplyPresetButton is null || DeletePresetButton is null) return;
        ApplyPresetButton.IsEnabled = DeletePresetButton.IsEnabled = PresetSelect.SelectedItem is PopupPreset;
    }

    private void OnSavePreset(object sender, RoutedEventArgs e)
    {
        var settings = OptionsStorage.Osd;
        var presets = PopupPresetCodec.Decode(settings.PopupPresets);
        var name = PresetName.Text.Trim();
        var preset = PopupPreset.Capture(name, settings);
        if (!preset.IsValid()) { PresetStatus.Text = "Enter a valid name (1–40 characters)."; return; }
        if (presets.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        { PresetStatus.Text = "That name already exists. Use a different name or delete the old preset."; return; }
        if (presets.Length >= PopupPresetCodec.Limit) { PresetStatus.Text = "Preset limit reached. Delete an unused preset first."; return; }
        settings.PopupPresets = PopupPresetCodec.Encode(presets.Append(preset));
        PresetSelect.SelectedItem = ((PopupPreset[])PresetSelect.ItemsSource).First(p => p.Name == name);
        PresetName.Clear();
        PresetStatus.Text = $"Saved {name}.";
    }

    private void OnApplyPreset(object sender, RoutedEventArgs e)
    {
        if (PresetSelect.SelectedItem is not PopupPreset preset) return;
        preset.Apply(OptionsStorage.Osd);
        PresetStatus.Text = $"Applied {preset.Name}.";
    }

    private void OnDeletePreset(object sender, RoutedEventArgs e)
    {
        if (PresetSelect.SelectedItem is not PopupPreset preset) return;
        if (MessageBox.Show(Window.GetWindow(this), $"Delete {preset.Name}?", "Delete appearance preset",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var settings = OptionsStorage.Osd;
        settings.PopupPresets = PopupPresetCodec.Encode(PopupPresetCodec.Decode(settings.PopupPresets).Where(p => p.Name != preset.Name));
        PresetStatus.Text = $"Deleted {preset.Name}. Current appearance is unchanged.";
    }

    private int SelectedPreviewChannelCount =>
        PreviewChannelCountSelect.SelectedItem is int count ? count : DefaultPreviewChannelCount;

    private void OnPreviewChannelCountChanged(object sender, SelectionChangedEventArgs e)
    {
        // Reuse the same isolated options and control; no new appearance subscription,
        // mixer API call, persistent option or native presenter is involved.
        if (inlinePopup is not null) SetPreviewChannelCount(inlinePopup, SelectedPreviewChannelCount);
    }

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
        var snapshot = new OsdOptions();
        PopupPreset.Capture("Preview", OptionsStorage.Osd).Apply(snapshot);
        var popup = CreatePreviewPopup(snapshot, channelCount: SelectedPreviewChannelCount);
        popup.Margin = new Thickness(18);
        preview.Content = popup;
        preview.ShowDialog();
    }

    internal static OsdControl CreatePreviewPopup(OsdOptions options, BitmapSource artwork = null,
        int channelCount = DefaultPreviewChannelCount)
    {
        var popup = new OsdControl(options, artwork) { IsHitTestVisible = false };
        popup.MaxW = 700; popup.MaxH = 500; popup.Scale = options.Scale;
        SetPreviewChannelCount(popup, channelCount);
        return popup;
    }

    internal static void SetPreviewChannelCount(OsdControl popup, int count)
    {
        count = Math.Clamp(count, 1, PreviewChannels.Length);
        popup.MainContent.Children.Clear();
        foreach (var (label, value) in PreviewChannels.Take(count))
        {
            var strip = new StripControl { IsAnimationsEnabled = () => false };
            strip.StripLabel.Text = label;
            strip.LimiterCont.Visibility = Visibility.Collapsed;
            strip.FaderCont.SetDisplayedValue(value, false);
            var mute = new ButtonContainer();
            mute.Btn.Style = (Style)mute.Resources["MuteBtnStyle"];
            var muteIcon = new VoicemeeterOsdProgram.UiControls.Icon { Style = (Style)mute.Resources["MuteIcon"], Margin = new Thickness(1) };
            mute.Btn.Icon = muteIcon;
            mute.Btn.SetCurrentValue(OutlineTglBtn.StateProperty, label == "Chat" ? 1u : 0u);
            strip.ControlBtnsContainer.Children.Add(mute);
            var mono = new ButtonContainer();
            mono.Btn.Style = (Style)mono.Resources["MonoBtnStyle"];
            mono.Btn.Icon = new VoicemeeterOsdProgram.UiControls.Icon { Style = (Style)mono.Resources["MonoIcon"], Margin = new Thickness(2) };
            mono.Btn.SetCurrentValue(OutlineTglBtn.StateProperty, label == "Game" ? 1u : 0u);
            strip.ControlBtnsContainer.Children.Add(mono);
            var bus = new ButtonContainer();
            bus.Btn.Content = "A1";
            bus.Btn.SetCurrentValue(OutlineTglBtn.StateProperty, label == "Music" ? 0u : 1u);
            strip.ControlBtnsContainer.Children.Add(bus);
            popup.MainContent.Children.Add(strip);
        }
    }
}
