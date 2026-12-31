using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Buffers.Binary;
using VoicemeeterOsdProgram.Types;

namespace VoicemeeterOsdProgram.Options;

// The dictionary belongs to the popup's logical tree, not Application.Resources.
// BandWindow uses its own HwndSource; application-level resource updates do not reliably repaint it.
public static class PopupAppearance
{
    private sealed record Palette(string Surface, string Outline, string Fader, string Hot,
        string ValueBg, string ValueText, string Label, string Inactive, string Separator,
        string Cyan, string Orange, string Blue);

    private static Palette GetPalette(PopupTheme theme) => theme switch
    {
        PopupTheme.Black => new("#000000", "#FFFFFF", "#9ED8F4", "#F8634D", "#202933", "#F5FAFF", "#DDEBF5", "#8BACC0", "#40596B", "#68E6F8", "#E8B15F", "#81ACFF"),
        PopupTheme.White => new("#FFFFFF", "#296D72", "#296D72", "#B34131", "#184C54", "#FFFFFF", "#184C54", "#42666A", "#B4B5A7", "#176C75", "#825313", "#28559A"),
        PopupTheme.GtaVI => new("#FCB558", "#F19B53", "#A99AF8", "#F56A72", "#29223F", "#F4ECFF", "#F4ECFF", "#D5C9EE", "#A54F78", "#66DDE4", "#F7BA65", "#AB9CFA"),
        _ => new("#2C3D4D", "#70C399", "#70C399", "#F8634D", "#5F7889", "#FFFFFF", "#789CB9", "#5F7889", "#526574", "#68E6F8", "#E8B15F", "#296FFD")
    };

    // Explicit theme selection is different from reading a saved theme or applying a saved preset.
    // Keep the user's scale, opacity, border thickness and unrelated runtime settings.
    public static void SelectTheme(OsdOptions options, PopupTheme theme)
    {
        options.PopupTheme = theme;
        options.PopupBackgroundColor = options.PopupOutlineColor = options.PopupFaderColor = OsdOptions.ThemeColor;
        (options.PopupCorners, options.PopupFaderStyle, options.PopupIconStyle) = theme switch
        {
            PopupTheme.White => (PopupCorners.Square, PopupFaderStyle.Slim, PopupIconStyle.Pill),
            PopupTheme.Black => (PopupCorners.Original, PopupFaderStyle.Modern, PopupIconStyle.Pill),
            PopupTheme.GtaVI => (PopupCorners.Rounded, PopupFaderStyle.Modern, PopupIconStyle.Filled),
            _ => (PopupCorners.Original, PopupFaderStyle.Classic, PopupIconStyle.Classic)
        };
    }

    public static bool HasCuratedBackground(PopupTheme theme) => theme == PopupTheme.GtaVI;
    public static string DefaultBackgroundColor(PopupTheme theme) => GetPalette(theme).Surface;
    public static string DefaultOutlineColor(PopupTheme theme) => GetPalette(theme).Outline;
    public static string DefaultFaderColor(PopupTheme theme) => GetPalette(theme).Fader;

    public static string EffectiveBackgroundColor(OsdOptions options) =>
        !HasCuratedBackground(options.PopupTheme) && options.PopupBackgroundColor != OsdOptions.ThemeColor
            ? options.PopupBackgroundColor : DefaultBackgroundColor(options.PopupTheme);
    public static string EffectiveOutlineColor(OsdOptions options) => options.PopupOutlineColor != OsdOptions.ThemeColor
        ? options.PopupOutlineColor : DefaultOutlineColor(options.PopupTheme);
    public static string EffectiveFaderColor(OsdOptions options) => options.PopupFaderColor != OsdOptions.ThemeColor
        ? options.PopupFaderColor : DefaultFaderColor(options.PopupTheme);

    private static Color ColorOf(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static SolidColorBrush BrushOf(string hex) => new(ColorOf(hex));

    // Optional local-only artwork, never distributed in the public package. Load once per process.
    private static readonly Lazy<BitmapSource> LocalGtaMark = new(() =>
    {
        try
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "popup-neon-v.png");
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            return LoadLocalGtaArtwork(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FormatException or System.Runtime.InteropServices.COMException)
        { return null; }
    });

    // Validate the PNG IHDR before creating an eager WPF decoder. A tiny compressed
    // file can otherwise expand to a huge bitmap before the dimension check runs.
    internal static BitmapSource LoadLocalGtaArtwork(Stream stream)
    {
        if (stream.Length < 24 || stream.Length > 8 * 1024 * 1024) return null;
        Span<byte> header = stackalloc byte[24];
        stream.Position = 0;
        stream.ReadExactly(header);
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (!header[..8].SequenceEqual(signature) ||
            BinaryPrimitives.ReadUInt32BigEndian(header[8..12]) != 13 ||
            !header[12..16].SequenceEqual("IHDR"u8)) return null;
        uint width = BinaryPrimitives.ReadUInt32BigEndian(header[16..20]);
        uint height = BinaryPrimitives.ReadUInt32BigEndian(header[20..24]);
        if (width is 0 or > 4096 || height is 0 or > 4096) return null;

        stream.Position = 0;
        var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var bitmap = decoder.Frames[0];
        if (bitmap.PixelWidth != width || bitmap.PixelHeight != height) return null;
        bitmap.Freeze();
        return bitmap;
    }

    // The small settings color swatch shows the palette, not a rescaled logo.
    public static Brush CreateSurfaceBrush(OsdOptions options, double opacity) =>
        CreateSurfaceBrush(options, opacity, new Size(1, 1), null);

    private static BitmapSource ResolveArtwork(OsdOptions options, BitmapSource artwork) =>
        HasCuratedBackground(options.PopupTheme) ? artwork ?? LocalGtaMark.Value : null;

    // Draw the gradient over the complete popup and fit the independent transparent mark into
    // its actual interior. The mark keeps its aspect ratio even in narrow single-strip popups.
    // Combining both in one brush applies the user's background opacity exactly once.
    internal static Brush CreateSurfaceBrush(OsdOptions options, double opacity, Size size, BitmapSource artwork)
    {
        bool curated = HasCuratedBackground(options.PopupTheme);
        Brush brush = curated
            ? new LinearGradientBrush(new GradientStopCollection
                {
                    new(ColorOf("#FCB558"), 0), new(ColorOf("#F6537E"), 0.5), new(ColorOf("#7A3096"), 1)
                }, new Point(0.5, 0), new Point(0.5, 1))
            : BrushOf(EffectiveBackgroundColor(options));
        if (curated && artwork is not null)
        {
            if (size.IsEmpty || !double.IsFinite(size.Width) || !double.IsFinite(size.Height) ||
                size.Width <= 0 || size.Height <= 0) size = new Size(1, 1);
            var bounds = new Rect(0, 0, size.Width, size.Height);
            // The private mark has transparent padding, so 105% bitmap fit leaves the visible V inside the viewport.
            const double markFraction = 1.05;
            double fit = Math.Min(size.Width * markFraction / artwork.PixelWidth,
                                  size.Height * markFraction / artwork.PixelHeight);
            double width = artwork.PixelWidth * fit;
            double height = artwork.PixelHeight * fit;
            var markBounds = new Rect((size.Width - width) / 2, (size.Height - height) / 2, width, height);
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(brush, null, new RectangleGeometry(bounds)));
            group.Children.Add(new ImageDrawing(artwork, markBounds));
            brush = new DrawingBrush(group)
            {
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = bounds,
                Stretch = Stretch.Fill
            };
        }
        brush.Opacity = opacity;
        return brush;
    }

    internal static void RefreshSurface(ResourceDictionary resources, OsdOptions options, Size size, BitmapSource artwork = null) =>
        resources["OsdSurfaceBrush"] = CreateSurfaceBrush(options, options.BackgroundOpacity, size, ResolveArtwork(options, artwork));

    internal static void Bind(ResourceDictionary resources, OsdOptions options, Func<Size> getSize, BitmapSource artwork = null)
    {
        Apply(resources, options, getSize(), artwork);
        options.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(OsdOptions.PopupTheme) or nameof(OsdOptions.PopupCorners) or
                nameof(OsdOptions.PopupOutlineColor) or nameof(OsdOptions.PopupFaderColor) or
                nameof(OsdOptions.PopupBackgroundColor) or nameof(OsdOptions.PopupFaderStyle) or nameof(OsdOptions.PopupIconStyle))
                Apply(resources, options, getSize(), artwork);
            else if (e.PropertyName is nameof(OsdOptions.BackgroundOpacity) or nameof(OsdOptions.BorderThickness))
                RefreshSurface(resources, options, getSize(), artwork);
        };
    }

    private static bool IsLight(string hex)
    {
        var c = ColorOf(hex);
        static double Linear(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B) > 0.179;
    }

    private static void Apply(ResourceDictionary resources, OsdOptions options, Size size, BitmapSource artwork)
    {
        Application.Current?.Dispatcher.VerifyAccess();
        var palette = GetPalette(options.PopupTheme);
        string surface = EffectiveBackgroundColor(options);
        bool customSurface = !HasCuratedBackground(options.PopupTheme) && surface != palette.Surface;
        bool light = IsLight(surface);
        bool curated = HasCuratedBackground(options.PopupTheme);
        // Keep legacy palettes pixel-identical. An explicitly chosen background needs automatic text contrast.
        if (customSurface)
            palette = palette with {
                Label = light ? "#111111" : "#FFFFFF", Inactive = light ? "#222222" : "#F2F2F2",
                Separator = light ? "#737373" : "#909090", Hot = light ? "#9A291D" : "#FF9A90",
                Cyan = light ? "#07535B" : "#95E7F0", Orange = light ? "#70420A" : "#FFD49B",
                Blue = light ? "#183E86" : "#BAD2FF"
            };
        bool square = options.PopupCorners == PopupCorners.Square;
        bool rounded = options.PopupCorners == PopupCorners.Rounded;
        double trackWidth = options.PopupFaderStyle switch { PopupFaderStyle.Modern => 12, PopupFaderStyle.Slim => 8, _ => 20 };
        string faderColor = EffectiveFaderColor(options);
        resources["OsdOutlineBrush"] = BrushOf(EffectiveOutlineColor(options));
        resources["OsdSurfaceColor"] = ColorOf(surface);
        RefreshSurface(resources, options, size, artwork);
        resources["OsdPopupRadius"] = new CornerRadius(square ? 0 : rounded ? 16 : 8);
        resources["OsdPopupPadding"] = new Thickness(rounded ? 4 : 0);
        resources["OsdFaderStyle"] = options.PopupFaderStyle;
        resources["OsdIconStyle"] = options.PopupIconStyle;
        resources["OsdFaderTrackWidth"] = trackWidth;
        resources["OsdFaderTrackRadius"] = new CornerRadius(trackWidth / 2);
        resources["OsdFaderTrackCapHeight"] = options.PopupFaderStyle == PopupFaderStyle.Classic ? 20d : 21d;
        resources["OsdFaderTrackCapFillHeight"] = options.PopupFaderStyle == PopupFaderStyle.Classic ? 10d : 22d - trackWidth / 2;
        resources["OsdFaderTrackBrush"] = options.PopupFaderStyle == PopupFaderStyle.Classic
            ? Brushes.Transparent : BrushOf(light ? "#D5DEE7" : "#454454");
        resources["OsdIconRadius"] = new CornerRadius(options.PopupIconStyle == PopupIconStyle.Classic ? 6 : 11);
        // Keep only small local contrast plates; the bright background is not dimmed.
        resources["OsdLabelBackdrop"] = curated ? BrushOf("#E624182D") : Brushes.Transparent;
        resources["OsdLabelRadius"] = new CornerRadius(curated ? 6 : 0);
        resources["OsdButtonBackdrop"] = curated ? BrushOf("#E624182D") : Brushes.Transparent;
        resources["OsdFaderBackdrop"] = curated ? BrushOf("#E624182D") : Brushes.Transparent;
        resources["OsdFaderBackdropWidth"] = curated ? trackWidth + 4 : 0d;
        resources["OsdFaderBackdropRadius"] = new CornerRadius((trackWidth + 4) / 2);
        // Existing OSD control/label color resources are shadowed only within this popup.
        void SetColor(string name, string hex)
        {
            resources[name + "Color"] = ColorOf(hex);
            resources[name + "Brush"] = BrushOf(hex);
        }
        SetColor("VmActiveElementMain", palette.Fader);
        SetColor("VmActiveElementRed", palette.Hot);
        SetColor("VmActiveElementCyan", palette.Cyan);
        SetColor("VmActiveElementOrange", palette.Orange);
        SetColor("VmActiveElementBlue", palette.Blue);
        SetColor("VmDarkLighterText", palette.Label);
        SetColor("VmDarkElement", palette.Inactive);
        SetColor("VmSep", palette.Separator);
        resources["FaderNormalColor"] = ColorOf(faderColor);
        resources["FaderHotColor"] = ColorOf(palette.Hot);
        resources["FaderNormalBrush"] = BrushOf(faderColor);
        resources["FaderHotBrush"] = BrushOf(palette.Hot);
        resources["FaderValueBackground"] = BrushOf(palette.ValueBg);
        resources["FaderValueForeground"] = BrushOf(palette.ValueText);
    }
}
