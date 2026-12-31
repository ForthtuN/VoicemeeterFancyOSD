using System.Windows;
using System.Windows.Media;
using VoicemeeterOsdProgram.Types;

namespace VoicemeeterOsdProgram.Options;

// The dictionary belongs to the popup's logical tree, not Application.Resources.
// BandWindow uses its own HwndSource; application-level resource updates do not reliably repaint it.
public static class PopupAppearance
{
    public static void Bind(ResourceDictionary resources, OsdOptions options)
    {
        Apply(resources, options);
        options.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(OsdOptions.PopupTheme) or nameof(OsdOptions.PopupCorners) or
                nameof(OsdOptions.PopupOutlineColor) or nameof(OsdOptions.PopupFaderColor))
                Apply(resources, options);
            else if (e.PropertyName == nameof(OsdOptions.BackgroundOpacity))
                ApplySurfaceOpacity(resources, options);
        };
    }

    private static string ThemeFaderColor(PopupTheme theme) => theme switch
    {
        PopupTheme.Black => "#9ED8F4",
        PopupTheme.White => "#296D72",
        _ => "#70C399"
    };

    public static string DefaultOutlineColor(PopupTheme theme) => theme == PopupTheme.Black ? "#FFFFFF" : ThemeFaderColor(theme);
    public static string DefaultFaderColor(PopupTheme theme) => ThemeFaderColor(theme);

    public static string EffectiveOutlineColor(OsdOptions options) => options.PopupOutlineColor != OsdOptions.ThemeColor
        ? options.PopupOutlineColor : DefaultOutlineColor(options.PopupTheme);

    public static string EffectiveFaderColor(OsdOptions options) => options.PopupFaderColor != OsdOptions.ThemeColor
        ? options.PopupFaderColor : DefaultFaderColor(options.PopupTheme);

    private static Color ColorOf(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static SolidColorBrush BrushOf(string hex) => new(ColorOf(hex));

    private static void ApplySurfaceOpacity(ResourceDictionary resources, OsdOptions options)
    {
        resources["OsdSurfaceBrush"] = new SolidColorBrush((Color)resources["OsdSurfaceColor"]) { Opacity = options.BackgroundOpacity };
    }

    public static void Apply(ResourceDictionary resources, OsdOptions options)
    {
        Application.Current?.Dispatcher.VerifyAccess();
        var (surface, hot, valueBg, valueText, label, inactive, separator, cyan, orange, blue) = options.PopupTheme switch
        {
            PopupTheme.Black => ("#000000", "#F8634D", "#202933", "#F5FAFF", "#DDEBF5", "#8BACC0", "#40596B", "#68E6F8", "#E8B15F", "#81ACFF"),
            PopupTheme.White => ("#FFFFFF", "#B34131", "#184C54", "#FFFFFF", "#184C54", "#42666A", "#B4B5A7", "#176C75", "#825313", "#28559A"),
            _ => ("#2C3D4D", "#F8634D", "#5F7889", "#FFFFFF", "#789CB9", "#5F7889", "#526574", "#68E6F8", "#E8B15F", "#296FFD")
        };
        bool square = options.PopupCorners == PopupCorners.Square;
        bool rounded = options.PopupCorners == PopupCorners.Rounded;
        string normal = ThemeFaderColor(options.PopupTheme);
        string faderColor = EffectiveFaderColor(options);
        resources["OsdOutlineBrush"] = BrushOf(EffectiveOutlineColor(options));
        resources["OsdSurfaceColor"] = ColorOf(surface);
        ApplySurfaceOpacity(resources, options);
        resources["OsdPopupRadius"] = new CornerRadius(square ? 0 : rounded ? 16 : 8);
        resources["OsdPopupPadding"] = new Thickness(rounded ? 4 : 0);
        // Existing OSD control/label color resources are shadowed only within this popup.
        void SetColor(string name, string hex)
        {
            resources[name + "Color"] = ColorOf(hex);
            resources[name + "Brush"] = BrushOf(hex);
        }
        SetColor("VmActiveElementMain", normal);
        SetColor("VmActiveElementRed", hot);
        SetColor("VmActiveElementCyan", cyan);
        SetColor("VmActiveElementOrange", orange);
        SetColor("VmActiveElementBlue", blue);
        SetColor("VmDarkLighterText", label);
        SetColor("VmDarkElement", inactive);
        SetColor("VmSep", separator);
        resources["FaderNormalColor"] = ColorOf(faderColor);
        resources["FaderHotColor"] = ColorOf(hot);
        resources["FaderNormalBrush"] = BrushOf(faderColor);
        resources["FaderHotBrush"] = BrushOf(hot);
        resources["FaderValueBackground"] = BrushOf(valueBg);
        resources["FaderValueForeground"] = BrushOf(valueText);
    }
}
