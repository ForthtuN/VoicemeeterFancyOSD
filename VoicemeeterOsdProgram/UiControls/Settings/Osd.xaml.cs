using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.ComponentModel;
using AtgDev.Voicemeeter.Types;
using VoicemeeterOsdProgram.Core;
using VoicemeeterOsdProgram.Factories;
using VoicemeeterOsdProgram.Types;
using VoicemeeterOsdProgram.UiControls.OSD.Strip;
using VoicemeeterOsdProgram.UiControls.OSD;
using VoicemeeterOsdProgram.Options;

namespace VoicemeeterOsdProgram.UiControls.Settings;

public partial class Osd : UserControl
{
    private sealed record ThemeChoice(PopupTheme Theme, string Label);
    private const int DefaultPreviewChannelCount = 3;
    private bool syncingPreviewCount;
    private VoicemeeterType previewType = VoicemeeterType.Banana;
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
        PreviewChannelCountSelect.ItemsSource = Enumerable.Range(1, 8);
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
            inlinePopup = CreatePreviewPopup(previewOptions, channelCount: SelectedPreviewChannelCount, type: previewType);
            inlinePopup.MaxW = 420;
            inlinePopup.MaxH = 230;
            InlinePreview.Content = inlinePopup;
        }
        RefreshAppearance();
        RefreshPreviewLayout();
        RefreshPresets();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => OptionsStorage.Osd.PropertyChanged -= OnAppearanceChanged;

    private void OnAppearanceChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OsdOptions.PopupPresets)) RefreshPresets();
        else if (e.PropertyName is nameof(OsdOptions.AlwaysShowElements) or nameof(OsdOptions.NeverShowElements) or
            nameof(OsdOptions.IgnoreStripsIndexes) or nameof(OsdOptions.IsInteractable) or nameof(OsdOptions.UseHdrFriendlyOpaqueRenderer))
            RefreshPreviewLayout();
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

    private static void CopyPreviewLayout(OsdOptions from, OsdOptions to)
    {
        to.AlwaysShowElements = from.AlwaysShowElements;
        to.NeverShowElements = from.NeverShowElements;
        to.IgnoreStripsIndexes = from.IgnoreStripsIndexes;
        to.IsInteractable = from.IsInteractable;
        to.UseHdrFriendlyOpaqueRenderer = from.UseHdrFriendlyOpaqueRenderer;
    }

    private static Brush PreviewBackdrop(OsdOptions options) =>
        new SolidColorBrush(options.UseHdrFriendlyOpaqueRenderer && !options.IsInteractable
            ? Color.FromRgb(15,15,20) : Color.FromRgb(71,80,91));

    private void RefreshPreviewLayout()
    {
        if (inlinePopup is null) return;
        CopyPreviewLayout(OptionsStorage.Osd, previewOptions);
        previewType = VoicemeeterApiClient.ProgramType;
        int capacity = OsdContentFactory.GainPreviewCapacity(previewOptions, previewType);
        int count = Math.Min(SelectedPreviewChannelCount, Math.Max(1, capacity));
        syncingPreviewCount = true;
        try
        {
            PreviewChannelCountSelect.ItemsSource = Enumerable.Range(1, capacity);
            PreviewChannelCountSelect.SelectedItem = capacity > 0 ? count : null;
        }
        finally { syncingPreviewCount = false; }
        PreviewChannelCountSelect.IsEnabled = capacity > 0;
        LargerPreviewButton.IsEnabled = capacity > 0;
        PreviewEmptyMessage.Visibility = capacity == 0 ? Visibility.Visible : Visibility.Collapsed;
        InlinePreviewBorder.Visibility = capacity == 0 ? Visibility.Collapsed : Visibility.Visible;
        InlinePreviewBorder.Background = PreviewBackdrop(previewOptions);
        SetPreviewChannelCount(inlinePopup, count, previewType);
    }

    private void OnPreviewChannelCountChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!syncingPreviewCount && inlinePopup is not null)
            SetPreviewChannelCount(inlinePopup, SelectedPreviewChannelCount, previewType);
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
        CopyPreviewLayout(OptionsStorage.Osd, snapshot);
        preview.Background = PreviewBackdrop(snapshot);
        var popup = CreatePreviewPopup(snapshot, channelCount: SelectedPreviewChannelCount, type: previewType);
        popup.Margin = new Thickness(18);
        preview.Content = popup;
        preview.ShowDialog();
    }

    internal static OsdControl CreatePreviewPopup(OsdOptions options, BitmapSource artwork = null,
        int channelCount = DefaultPreviewChannelCount, VoicemeeterType type = VoicemeeterType.Banana, bool allControls = false)
    {
        var popup = new OsdControl(options, artwork) { IsHitTestVisible = false };
        popup.MaxW = 700; popup.MaxH = 500; popup.Scale = options.Scale;
        SetPreviewChannelCount(popup, channelCount, type, allControls);
        return popup;
    }

    internal static void SetPreviewChannelCount(OsdControl popup, int count,
        VoicemeeterType type = VoicemeeterType.Banana, bool allControls = false) =>
        OsdContentFactory.FillGainPreview(popup, type, count, allControls);
}
