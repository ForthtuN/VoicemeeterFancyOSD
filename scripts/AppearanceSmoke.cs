using System;
using System.Linq;
using System.Collections.Generic;
using System.Collections.Immutable;
using AtgDev.Voicemeeter.Types;
using VoicemeeterOsdProgram.Factories;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VoicemeeterOsdProgram.Options;
using VoicemeeterOsdProgram.Types;
using VoicemeeterOsdProgram.UiControls.OSD.Strip;
using VoicemeeterOsdProgram.UiControls.Settings;

// A separate test entry point, built only by the smoke-test script. Never starts
// the production App, Voicemeeter API, tray icon, updater, or HDR presenter.
internal static class AppearanceSmoke
{
    [STAThread]
    private static void Main()
    {
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = new Application();
        foreach (var file in new[] { "Colors.xaml", "Button.xaml", "TextBox.xaml", "Slider.xaml" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/VoicemeeterFancyOsd;component/Resources/Voicemeeter/" + file)
            });

        CheckPopup(app);
        CheckAppearanceV2();
        CheckArtworkCoverage();
        CheckLocalArtworkBounds();
        CheckNativeCornerGeometry();
        CheckPreviewChannelCounts();
        CheckPicker();
        CheckBlockedPresenterHide();
        CheckStartupDisplayRecovery();
        Console.WriteLine("Appearance smoke passed: popup themes, corners, independent colors, scaling, and dark picker.");
    }

    private static HwndSource HiddenSource(FrameworkElement root, int width, int height)
    {
        var source = new HwndSource(new HwndSourceParameters("Appearance smoke")
        {
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP, deliberately not WS_VISIBLE
            Width = width, Height = height, PositionX = -10000, PositionY = -10000
        });
        source.RootVisual = root;
        return source;
    }

    private static void Layout(FrameworkElement root)
    {
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static Color ReadColor(Brush brush) => ((SolidColorBrush)brush).Color;

    private static void Render(FrameworkElement root, double dpi)
    {
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(root.ActualWidth * dpi / 96),
            (int)Math.Ceiling(root.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(root);
    }

    private static void CheckPopup(Application app)
    {
        var options = new OsdOptions();
        var popup = Osd.CreatePreviewPopup(options, allControls: true);
        popup.AllowAutoUpdateSeparators = false;
        var root = new Border { Background = Brushes.Gray, Padding = new Thickness(10), Child = popup };
        using var source = HiddenSource(root, 640, 500);
        Layout(root);
        var border = (Border)popup.FindName("PopupBorder");
        var strips = popup.MainContent.Children.Cast<StripControl>().ToArray();
        var faders = strips.Select(s => (ClrChangeSlider)s.FaderCont.FindName("Fader")).ToArray();
        var mute = strips.Select(s => s.ControlBtnsContainer.Children.Cast<ButtonContainer>().Last().Btn).ToArray();

        foreach (var theme in Enum.GetValues<PopupTheme>())
        foreach (var corners in Enum.GetValues<PopupCorners>())
        {
            options.PopupTheme = theme;
            options.PopupCorners = corners;
            Layout(root);
            Require(border.CornerRadius.TopLeft == (corners == PopupCorners.Square ? 0 : corners == PopupCorners.Rounded ? 16 : 8), "outer corner");
            if (PopupAppearance.HasCuratedBackground(theme)) Require(border.Background is LinearGradientBrush, "curated surface gradient");
            else Require(ReadColor(border.Background) == (Color)popup.Resources["OsdSurfaceColor"], "popup surface");
            Require(ReadColor(border.BorderBrush) == (Color)ColorConverter.ConvertFromString(PopupAppearance.EffectiveOutlineColor(options)), "popup outline");
            Require(ReadColor(faders[0].Background) == (Color)popup.Resources["FaderNormalColor"], "stationary negative");
            Require(ReadColor(faders[1].Background) == (Color)popup.Resources["FaderNormalColor"], "stationary zero");
            Require(ReadColor(faders[2].Background) == (Color)popup.Resources["FaderHotColor"], "stationary positive");
            Require(ReadColor(strips[0].StripLabel.Foreground) == (Color)popup.Resources["VmDarkLighterTextColor"], "label color");
            Require(ReadColor(mute[0].NormalColor) == (Color)popup.Resources["VmDarkElementColor"], "button color");
            faders[0].Value = 3; faders[2].Value = -12; Layout(root);
            Require(ReadColor(faders[0].Background) == (Color)popup.Resources["FaderHotColor"], "positive crossing");
            Require(ReadColor(faders[2].Background) == (Color)popup.Resources["FaderNormalColor"], "negative crossing");
            faders[0].Value = -12; faders[2].Value = 3;
            foreach (double scale in new[] { 0.5, 1, 2 })
            {
                popup.MaxW = 500; popup.MaxH = 450; popup.Scale = scale; Layout(root);
                Require(root.ActualHeight > 0 && root.ActualHeight <= 500, "scaled layout");
                foreach (double dpi in new[] { 96, 144, 192 }) Render(root, dpi);
            }
        }

        options.PopupTheme = PopupTheme.Black; Layout(root);
        Require(ReadColor(border.BorderBrush) == Colors.White, "black theme default outline");
        var blue = Color.FromRgb(158, 216, 244);
        Require(ReadColor(faders[0].Background) == blue, "black theme default accent");
        options.PopupOutlineColor = "#FFB000"; Layout(root);
        Require(ReadColor(border.BorderBrush) == Color.FromRgb(255,176,0), "outline override");
        Require(ReadColor(faders[0].Background) == blue, "outline independent from fader");
        options.PopupFaderColor = "#7BE88E"; Layout(root);
        Require(ReadColor(faders[0].Background) == Color.FromRgb(123,232,142), "fader override");
        Require(ReadColor(faders[2].Background) == Color.FromRgb(248,99,77), "positive indicator preserved");
        Require(ReadColor(border.BorderBrush) == Color.FromRgb(255,176,0), "fader independent from outline");
        options.PopupTheme = PopupTheme.White; Layout(root);
        Require(ReadColor(border.BorderBrush) == Color.FromRgb(255,176,0), "outline persists across theme");
        Require(ReadColor(faders[0].Background) == Color.FromRgb(123,232,142), "fader persists across theme");
        options.PopupOutlineColor = OsdOptions.ThemeColor; Layout(root);
        Require(ReadColor(border.BorderBrush) == Color.FromRgb(41,109,114), "outline reset");
        Require(ReadColor(faders[0].Background) == Color.FromRgb(123,232,142), "outline reset independent");
        options.PopupFaderColor = OsdOptions.ThemeColor; Layout(root);
        Require(ReadColor(faders[0].Background) == Color.FromRgb(41,109,114), "fader reset");
        Require(faders[0].Value == -12 && faders[1].Value == 0 && faders[2].Value == 3, "appearance must not change gain");
        options.BackgroundOpacity = 0.42; Layout(root);
        Require(Math.Abs(border.Background.Opacity - 0.42) < 1e-6, "opacity");
        Require((Color)app.Resources["VmBgMainColor"] == Color.FromRgb(44,61,77), "global settings palette unchanged");
        Console.WriteLine("Popup: 12 theme/corner combinations, live colors, independent resets, scale 0.5/1/2, 96/144/192 DPI.");
    }

    private static void CheckAppearanceV2()
    {
        string output = Environment.GetEnvironmentVariable("FANCYOSD_PREVIEW_DIR");
        var options = new OsdOptions();
        var popup = Osd.CreatePreviewPopup(options, allControls: true);
        var root = new Border { Background = new SolidColorBrush(Color.FromRgb(71, 80, 91)), Padding = new Thickness(16), Child = popup };
        using var source = HiddenSource(root, 640, 500);
        var border = (Border)popup.FindName("PopupBorder");
        var strip = (StripControl)popup.MainContent.Children[0];
        var fader = (ClrChangeSlider)strip.FaderCont.FindName("Fader");
        var button = strip.ControlBtnsContainer.Children.Cast<ButtonContainer>().Last().Btn;

        void Save(string name)
        {
            Layout(root);
            if (string.IsNullOrEmpty(output)) return;
            System.IO.Directory.CreateDirectory(output);
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * 1.5),
                (int)Math.Ceiling(root.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = System.IO.File.Create(System.IO.Path.Combine(output, name + ".png"));
            png.Save(stream);
        }
        foreach (var theme in Enum.GetValues<PopupTheme>())
        {
            PopupAppearance.SelectTheme(options, theme);
            Layout(root);
            Require((PopupFaderStyle)fader.Tag == options.PopupFaderStyle, "theme fader style");
            Require((PopupIconStyle)button.Tag == options.PopupIconStyle, "theme button style");
            Save(theme.ToString());
        }

        PopupAppearance.SelectTheme(options, PopupTheme.GtaVI);
        options.PopupBackgroundColor = "#FFFFFF"; // INI/preset cannot override the curated surface.
        options.PopupOutlineColor = "#FAF2E0";
        options.PopupFaderColor = "#72D7FF";
        options.PopupCorners = PopupCorners.Square;
        options.PopupIconStyle = PopupIconStyle.Classic;
        options.PopupFaderStyle = PopupFaderStyle.Slim;
        options.BackgroundOpacity = 0.75;
        Layout(root);
        Require(border.Background is LinearGradientBrush gradient && gradient.GradientStops.Count == 3 && Math.Abs(gradient.Opacity - 0.75) < 1e-6, "curated gradient survives opacity and override");
        Require(ReadColor(border.BorderBrush) == (Color)ColorConverter.ConvertFromString("#FAF2E0"), "GTA outline override");
        Require(ReadColor(fader.Background) == (Color)ColorConverter.ConvertFromString("#72D7FF"), "GTA fader override");
        Require((PopupIconStyle)button.Tag == PopupIconStyle.Classic && (PopupFaderStyle)fader.Tag == PopupFaderStyle.Slim, "GTA custom style");
        Require(border.CornerRadius.TopLeft == 0, "GTA custom corners");
        Save("GtaVI-custom");
        var track = (Border)fader.Template.FindName("TrackWrap", fader);
        Require(track.Width == 8, "Slim track width");
        options.PopupFaderStyle = PopupFaderStyle.Modern; Layout(root);
        Require(track.Width == 12, "Modern track width");
        options.PopupFaderStyle = PopupFaderStyle.Classic; Layout(root);
        Require(track.Width == 20, "Classic track width");
        PopupAppearance.SelectTheme(options, PopupTheme.Original); Layout(root);
        Require(border.Background is SolidColorBrush, "gradient discarded when leaving GTA theme");
        Require(ReadColor(border.Background) == Color.FromRgb(44,61,77), "original surface unchanged");
        Require(options.PopupBackgroundColor == OsdOptions.ThemeColor, "theme resets overrides");
        options.PopupBackgroundColor = "#EEEEEE"; Layout(root);
        Require(ReadColor(border.Background) == Color.FromRgb(238,238,238), "normal theme background override");
        Require(ReadColor(strip.StripLabel.Foreground) == Color.FromRgb(17,17,17), "automatic contrast for custom light background");
        Require(fader.Value == -12, "style and theme changes must not change gain");
        Console.WriteLine("V2: curated gradient, free outline/fader overrides, style geometry, actual WPF preview PNGs.");
    }

    // A public runner never receives the private logo. Exercise the same proportional
    // layout with an independent, non-square transparent mark and actual changing strip count.
    private static void CheckArtworkCoverage()
    {
        const int markWidth = 100, markHeight = 72;
        var pixels = new byte[markWidth * markHeight * 4];
        int minX = markWidth, minY = markHeight, maxX = -1, maxY = -1;
        for (int y = 0; y < markHeight; y++)
        for (int x = 0; x < markWidth; x++)
        {
            // A plain geometric chevron (not the user's private asset).
            double center = y * 0.62;
            if (y < 3 || y > 65 || (Math.Abs(x - (10 + center)) > 6 &&
                                    Math.Abs(x - (90 - center)) > 6)) continue;
            int i = (y * markWidth + x) * 4;
            pixels[i] = 218; pixels[i + 1] = 244; pixels[i + 2] = 255; pixels[i + 3] = 255;
            minX = Math.Min(minX, x); minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
        }
        var artwork = BitmapSource.Create(markWidth, markHeight, 96, 96, PixelFormats.Bgra32, null, pixels, markWidth * 4);
        var options = new OsdOptions();
        PopupAppearance.SelectTheme(options, PopupTheme.GtaVI);
        void CheckFit(DrawingBrush full, Size size)
        {
            var group = (DrawingGroup)full.Drawing;
            var art = (ImageDrawing)group.Children[1];
            Require(full.Viewbox == new Rect(size), "full gradient viewport");
            Require(Math.Abs(art.Rect.Width / art.Rect.Height - (double)markWidth / markHeight) < 1e-6, "logo aspect ratio preserved");
            Require(Math.Abs(Math.Max(art.Rect.Width / size.Width, art.Rect.Height / size.Height) - 1.05) < 1e-6,
                "approved 105% bitmap fit");
            // The bitmap may extend slightly beyond the viewport, but all visible test artwork must fit.
            double left = art.Rect.Left + art.Rect.Width * minX / markWidth;
            double right = art.Rect.Left + art.Rect.Width * (maxX + 1) / markWidth;
            double top = art.Rect.Top + art.Rect.Height * minY / markHeight;
            double bottom = art.Rect.Top + art.Rect.Height * (maxY + 1) / markHeight;
            Require(left >= 0 && right <= size.Width && top >= 0 && bottom <= size.Height,
                "visible transparent-padded logo completely inside viewport");
            Require(Math.Abs(art.Rect.X + art.Rect.Width / 2 - size.Width / 2) < 1e-6 &&
                Math.Abs(art.Rect.Y + art.Rect.Height / 2 - size.Height / 2) < 1e-6, "logo centered");
        }

        foreach (var (w, h) in new[] { (71, 192), (380, 192) })
        {
            var size = new Size(w, h);
            var full = (DrawingBrush)PopupAppearance.CreateSurfaceBrush(options, 1, size, artwork);
            CheckFit(full, size);
            var surface = new Border { Width = w, Height = h, Background = full };
            Layout(surface);
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(surface);
            var top = new byte[4];
            var bottom = new byte[4];
            bmp.CopyPixels(new Int32Rect(w / 2, 1, 1, 1), top, 4, 0);
            bmp.CopyPixels(new Int32Rect(w / 2, h - 2, 1, 1), bottom, 4, 0);
            Require(top[3] >= 250 && bottom[3] >= 250, "full bleed at both endpoints");
            Require(top[2] > 170 && bottom[0] > 100 && bottom[2] > 80, "artwork endpoints remain vivid");
        }

        var popup = Osd.CreatePreviewPopup(options, artwork);
        var root = new Border { Background = Brushes.DimGray, Padding = new Thickness(12), Child = popup };
        using var source = HiddenSource(root, 640, 500);
        var border = (Border)popup.FindName("PopupBorder");
        Size CurrentSize() => new(border.ActualWidth - 2 * options.BorderThickness,
                                  border.ActualHeight - 2 * options.BorderThickness);
        string output = Environment.GetEnvironmentVariable("FANCYOSD_PREVIEW_DIR");
        void Save(string name)
        {
            if (string.IsNullOrEmpty(output)) return;
            System.IO.Directory.CreateDirectory(output);
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * 1.5),
                (int)Math.Ceiling(root.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = System.IO.File.Create(System.IO.Path.Combine(output, name + ".png"));
            encoder.Save(stream);
        }
        Layout(root);
        var wideSize = CurrentSize();
        CheckFit((DrawingBrush)border.Background, wideSize);
        Save("GtaVI-three-strip-mark-synthetic");

        while (popup.MainContent.Children.Count > 1) popup.MainContent.Children.RemoveAt(1);
        var strip = (StripControl)popup.MainContent.Children[0];
        strip.StripLabel.Text = "A1";
        strip.ControlBtnsContainer.Children.Clear();
        strip.FaderCont.SetDisplayedValue(-40, false);
        Layout(root);
        var narrowSize = CurrentSize();
        Require(narrowSize.Width < wideSize.Width && narrowSize.Height > narrowSize.Width, "one-strip portrait popup");
        CheckFit((DrawingBrush)border.Background, narrowSize);
        Save("GtaVI-one-strip-mark-synthetic");
        options.BackgroundOpacity = 0.75;
        Layout(root);
        var opacity = (DrawingBrush)border.Background;
        Require(Math.Abs(opacity.Opacity - 0.75) < 1e-6, "user opacity is applied exactly once");
        CheckFit(opacity, narrowSize);
        Require(ReadColor(strip.StripLabel.Foreground) == (Color)ColorConverter.ConvertFromString("#F4ECFF"), "label legibility");
        Require(((SolidColorBrush)popup.Resources["OsdLabelBackdrop"]).Color.A > 200, "localized label backplate");
        Require(((SolidColorBrush)popup.Resources["OsdFaderBackdrop"]).Color.A > 200, "localized track backplate");
        Console.WriteLine("GTA artwork: 105% fit, visible mark inside full-bleed 71×192 and wide viewports, live resize, opacity applied once.");
    }

    private static void CheckLocalArtworkBounds()
    {
        static System.IO.MemoryStream Png(int width, int height)
        {
            var stream = new System.IO.MemoryStream();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width,height,96,96,
                PixelFormats.Bgra32,null,new byte[width*height*4],width*4)));
            encoder.Save(stream);
            return stream;
        }
        BitmapSource decoded;
        using (var accepted = Png(3,2)) decoded = PopupAppearance.LoadLocalGtaArtwork(accepted);
        Require(decoded is not null && decoded.IsFrozen && decoded.PixelWidth==3 && decoded.PixelHeight==2,
            "valid PNG decoded and detached from stream");
        using var tooWide=Png(4097,1);
        using var tooTall=Png(1,4097);
        Require(tooWide.Length<8*1024*1024 && PopupAppearance.LoadLocalGtaArtwork(tooWide) is null,
            "compressed over-width PNG rejected before decode");
        Require(tooTall.Length<8*1024*1024 && PopupAppearance.LoadLocalGtaArtwork(tooTall) is null,
            "compressed over-height PNG rejected before decode");
        using var invalid=new System.IO.MemoryStream(new byte[24]);
        Require(PopupAppearance.LoadLocalGtaArtwork(invalid) is null,"non-PNG header rejected");
        var options=new OsdOptions();
        PopupAppearance.SelectTheme(options,PopupTheme.GtaVI);
        Require(PopupAppearance.CreateSurfaceBrush(options,1) is LinearGradientBrush,
            "settings swatch uses undistorted gradient");
        Console.WriteLine("Local artwork: validate PNG header and dimensions before eager decoding; gradient-only swatch.");
    }

    private static void CheckPreviewChannelCounts()
    {
        var options = new OsdOptions();
        PopupAppearance.SelectTheme(options, PopupTheme.GtaVI);
        var popup = Osd.CreatePreviewPopup(options);
        Require(popup.MainContent.Children.Count == 3, "default preview count");
        var first=(StripControl)popup.MainContent.Children[0];
        Require(first.StripLabel.Text=="A1" && first.FaderCont.Visibility==Visibility.Visible &&
            first.LimiterCont.Visibility==Visibility.Collapsed &&
            first.ControlBtnsContainer.Children.Cast<ButtonContainer>().All(b=>b.Visibility==Visibility.Collapsed),
            "Banana gain change shows A1 and fader only by default");
        options.AlwaysShowElements=ImmutableHashSet.Create(StripElements.Mute,StripElements.EQ);
        Osd.SetPreviewChannelCount(popup,1);
        first=(StripControl)popup.MainContent.Children[0];
        Require(first.ControlBtnsContainer.Children.Cast<ButtonContainer>().Count(b=>b.Visibility==Visibility.Visible)==2,
            "configured always-show controls visible");
        options.NeverShowElements=ImmutableHashSet.Create(StripElements.Mute);
        Osd.SetPreviewChannelCount(popup,1);
        first=(StripControl)popup.MainContent.Children[0];
        Require(first.ControlBtnsContainer.Children.Cast<ButtonContainer>().Count(b=>b.Visibility==Visibility.Visible)==1,
            "never-show overrides always-show");
        options.NeverShowElements=ImmutableHashSet.Create(StripElements.Fader);
        Osd.SetPreviewChannelCount(popup,1);
        Require(popup.MainContent.Children.Count==0 && OsdContentFactory.GainPreviewCapacity(options,VoicemeeterType.Banana)==0,
            "hidden fader gain event has no popup");
        options.AlwaysShowElements=ImmutableHashSet<StripElements>.Empty;
        options.NeverShowElements=ImmutableHashSet<StripElements>.Empty;
        options.IgnoreStripsIndexes=ImmutableHashSet.Create(5u);
        Osd.SetPreviewChannelCount(popup,1);
        Require(((StripControl)popup.MainContent.Children[0]).StripLabel.Text=="A2","ignored A1 is skipped");
        options.IgnoreStripsIndexes=ImmutableHashSet<uint>.Empty;
        Osd.SetPreviewChannelCount(popup,8,VoicemeeterType.Standard);
        Require(popup.MainContent.Children.Count==5 && ((StripControl)popup.MainContent.Children[0]).StripLabel.Text=="A",
            "Standard has only five channels and singular output names");
        Osd.SetPreviewChannelCount(popup,8,VoicemeeterType.Potato);
        Require(popup.MainContent.Children.Count==8 && ((StripControl)popup.MainContent.Children[7]).StripLabel.Text=="B3",
            "Potato output channel layout");
        Osd.SetPreviewChannelCount(popup,3);
        var root = new Border { Background = Brushes.DimGray, Padding = new Thickness(10), Child = popup };
        using var source = HiddenSource(root, 800, 620);
        string output = Environment.GetEnvironmentVariable("FANCYOSD_PREVIEW_DIR");
        foreach (var (width, height) in new[] { (420d,230d), (700d,500d) })
        {
            popup.MaxW = width; popup.MaxH = height;
            foreach (int count in new[] { 1,3,8,1 })
            {
                Osd.SetPreviewChannelCount(popup,count);
                foreach (var corners in new[] { PopupCorners.Rounded, PopupCorners.Square })
                foreach (double scale in new[] { 0.5,1,2 })
                {
                    options.PopupCorners=corners; popup.Scale=scale;
                    Layout(root);
                    Require(popup.MainContent.Children.Count==count, "preview count after live change");
                    foreach (StripControl strip in popup.MainContent.Children)
                    {
                        var bounds=strip.TransformToAncestor(popup).TransformBounds(new Rect(strip.RenderSize));
                        Require(bounds.Width>0 && bounds.Height>0 && bounds.Left>=-1 && bounds.Top>=-1 &&
                            bounds.Right<=popup.ActualWidth+1 && bounds.Bottom<=popup.ActualHeight+1,
                            "all sample strips fit inside preview");
                    }
                    Render(root,144);
                    if (scale==1 && corners==PopupCorners.Rounded && !string.IsNullOrEmpty(output))
                    {
                        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth*1.5),
                            (int)Math.Ceiling(root.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);
                        bitmap.Render(root);
                        var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var stream=System.IO.File.Create(System.IO.Path.Combine(output,
                            $"Preview-{(width==420 ? "inline" : "large")}-{count}.png"));
                        encoder.Save(stream);
                    }
                }
            }
        }
        Osd.SetPreviewChannelCount(popup,0);
        Require(popup.MainContent.Children.Count==1, "preview lower bound");
        Osd.SetPreviewChannelCount(popup,99);
        Require(popup.MainContent.Children.Count==8, "preview upper bound");
        Require(Osd.CreatePreviewPopup(options, channelCount: 8).MainContent.Children.Count==8,
            "larger preview factory accepts selected count");
        Console.WriteLine("Preview channel counts: 1/3/8 and live changes, inline and larger constraints, wrapping, scale, rounded/square.");
    }

    private static void CheckNativeCornerGeometry()
    {
        var options = new OsdOptions();
        PopupAppearance.SelectTheme(options, PopupTheme.GtaVI);
        var popup = Osd.CreatePreviewPopup(options);
        var root = new Border { Background = Brushes.DimGray, Padding = new Thickness(12), Child = popup };
        using var source = HiddenSource(root, 640, 500);
        var border = (Border)popup.FindName("PopupBorder");
        string output = Environment.GetEnvironmentVariable("FANCYOSD_PREVIEW_DIR");
        foreach (var corners in new[] { PopupCorners.Original, PopupCorners.Square, PopupCorners.Rounded,
            PopupCorners.Original })
        {
            options.PopupCorners = corners;
            foreach (double scale in new[] { 0.5, 1, 2 })
            {
                popup.MaxW = 500; popup.MaxH = 450; popup.Scale = scale;
                Layout(root);
                foreach (double dpi in new[] { 1, 1.5, 2 })
                {
                    int w = (int)Math.Ceiling(popup.ActualWidth * dpi);
                    int h = (int)Math.Ceiling(popup.ActualHeight * dpi);
                    double logical = corners == PopupCorners.Original ? 8.5 : corners == PopupCorners.Rounded ? 16.5 : 0;
                    int expected = (int)Math.Min(Math.Round(logical * scale * dpi, MidpointRounding.AwayFromZero), Math.Min(w,h) / 2);
                    Require(popup.GetNativeCornerRadiusPixels(dpi,w,h) == expected, "native radius from actual corner, scale, DPI and extent");
                }
            }
            popup.Scale = 1;
            Layout(root);
            if (!string.IsNullOrEmpty(output))
            {
                System.IO.Directory.CreateDirectory(output);
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * 1.5),
                    (int)Math.Ceiling(root.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
                bitmap.Render(root);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = System.IO.File.Create(System.IO.Path.Combine(output, "Native-corners-" + corners + ".png"));
                encoder.Save(stream);
            }
        }
        Require(popup.GetNativeOutlineColor() == 0xFFF19B53u, "native stroke uses actual theme brush");
        options.PopupOutlineColor = "#1A2B3C";
        Layout(root);
        Require(popup.GetNativeOutlineColor() == 0xFF1A2B3Cu, "native stroke uses active custom brush");
        options.BorderThickness = 0;
        Layout(root);
        Require(popup.GetNativeOutlineColor() == 0, "native stroke disabled when border thickness is zero");
        options.PopupOutlineColor = OsdOptions.ThemeColor;
        options.BorderThickness = 4;
        options.PopupCorners = PopupCorners.Rounded;
        Layout(root);
        Require(popup.GetNativeCornerRadiusPixels(1, 500, 300) == 18, "outer radius includes half border thickness");
        options.PopupCorners = PopupCorners.Square;
        Layout(root);
        Require(popup.GetNativeCornerRadiusPixels(2, 500, 300) == 0, "square is never clipped");
        options.PopupCorners = PopupCorners.Rounded;
        Layout(root);
        Require(popup.GetNativeCornerRadiusPixels(2, 12, 72) == 6, "radius clamped to half smaller dimension");
        Console.WriteLine("Native corner geometry: live Original / Square / Rounded, 0.5–2 scale, 96/144/192 DPI, border thickness and bounds.");
    }

    // Exercise the actual BandWindow queue and independent DispatcherTimer on the
    // hosted Windows runner. The dummy child never consumes stdin. No OSD HWND is created.
    private static void CheckBlockedPresenterHide()
    {
        var band = new TopmostApp.Interop.BandWindow { Visibility = Visibility.Hidden };
        var type = typeof(TopmostApp.Interop.BandWindow);
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var info = new System.Diagnostics.ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true
        };
        info.ArgumentList.Add("-NoProfile");
        info.ArgumentList.Add("-NonInteractive");
        info.ArgumentList.Add("-Command");
        info.ArgumentList.Add("Start-Sleep -Seconds 30");
        var child = System.Diagnostics.Process.Start(info);
        int childId = child.Id;
        try
        {
            type.GetField("presenter", flags).SetValue(band, child);
            type.GetField("presenting", flags).SetValue(band, true);
            var pipe = child.StandardInput.BaseStream;
            var frame = System.Threading.Tasks.Task.Run(() => { pipe.Write(new byte[8 * 1024 * 1024]); pipe.Flush(); });
            type.GetMethod("TrackPresenterWrite", flags).Invoke(band, new object[] { frame, false });
            type.GetMethod("EndPresenting", flags).Invoke(band, null);
            Require(!frame.IsCompleted, "test child must actually block on the pipe");
            Require(!ReferenceEquals(frame, type.GetField("send", flags).GetValue(band)), "hide must be queued behind the blocked frame");
            var loop = new DispatcherFrame();
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            var poll = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal, (_, _) =>
            {
                if (type.GetField("presenter", flags).GetValue(band) is null || elapsed.Elapsed > TimeSpan.FromSeconds(7))
                    loop.Continue = false;
            }, Dispatcher.CurrentDispatcher);
            try { Dispatcher.PushFrame(loop); }
            finally { poll.Stop(); }
            Require(type.GetField("presenter", flags).GetValue(band) is null, "blocked presenter was not retired");
            Require((bool)type.GetField("rendererFailed", flags).GetValue(band), "fallback not marked");
            Require(band.Handle == IntPtr.Zero && band.Visibility == Visibility.Hidden, "hide must not reshow the OSD");
            try
            {
                using var retired = System.Diagnostics.Process.GetProcessById(childId);
                Require(retired.WaitForExit(2000), "retired child still alive");
            }
            catch (ArgumentException) { } // PID already exited.
            Console.WriteLine("Presenter: real blocked frame and queued hide were recovered without displaying an OSD.");
        }
        finally
        {
            // The product owns/disposes the Process object after recovery. If the test
            // failed before attaching it, kill only this explicitly launched child.
            if (type.GetField("presenter", flags).GetValue(band) is not null)
                type.GetMethod("ResetPresenter", flags).Invoke(band, null);
            try { if (!child.HasExited) child.Kill(); } catch (InvalidOperationException) { }
            child.Dispose();
        }
    }

    private static void CheckStartupDisplayRecovery()
    {
        var band = new TopmostApp.Interop.BandWindow();
        var type = typeof(TopmostApp.Interop.BandWindow);
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var starting = type.GetField("nativeStartupInProgress", flags);
        var pending = type.GetField("restoreAfterDisplayChange", flags);
        var queued = type.GetField("displayRestoreQueued", flags);
        starting.SetValue(band, true);
        // Visibility metadata calls Show(); the startup guard must suppress actual HWND creation.
        band.Visibility = Visibility.Visible;
        Require(band.Handle == IntPtr.Zero, "synthetic startup must not create an HWND");
        band.InvalidateRenderSource("WM_DISPLAYCHANGE");
        Require((bool)pending.GetValue(band), "display change during native startup must request a restore");
        Require(!(bool)queued.GetValue(band), "restore must wait until startup returns");
        starting.SetValue(band, false);
        type.GetMethod("QueueDisplayRestore", flags).Invoke(band, null);
        Require((bool)queued.GetValue(band), "restore must be queued after startup");
        // Verify that a real Hide cancels the queued recovery before pumping the dispatcher.
        band.Hide();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Require(!(bool)pending.GetValue(band) && band.Handle == IntPtr.Zero, "Hide must cancel a queued startup restore");
        Console.WriteLine("Presenter: display invalidation during native startup defers recovery; Hide cancels it.");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            yield return child;
            foreach (var item in Descendants(child)) yield return item;
        }
    }

    private static void CheckPicker()
    {
        var view = new PopupColorPickerView("Outline color", "#FFFFFF", "#FFFFFF", true);
        using var source = HiddenSource(view, 500, 700);
        Layout(view);
        var hex = (TextBox)view.FindName("HexInput");
        var apply = (Button)view.FindName("ApplyButton");
        var red = (Slider)view.FindName("RedSlider");
        var green = (Slider)view.FindName("GreenSlider");
        var blue = (Slider)view.FindName("BlueSlider");
        var palette = (UniformGrid)view.FindName("Palette");
        Require(view.SelectedColor == OsdOptions.ThemeColor, "opening without edit must preserve theme");
        Require(hex.Text == "#FFFFFF" && red.Value == 255 && green.Value == 255 && blue.Value == 255, "initial values");
        Require(palette.Children.Count == 16, "preset count");
        hex.Text = "#XYZ123"; Layout(view); Require(!apply.IsEnabled, "invalid HEX");
        hex.Text = "#12345678"; Layout(view); Require(!apply.IsEnabled, "ARGB must not be silently truncated");
        hex.Text = "123abc"; Layout(view);
        Require(apply.IsEnabled && view.SelectedColor == "#123ABC", "valid HEX normalization");
        Require(red.Value == 18 && green.Value == 58 && blue.Value == 188, "HEX to RGB");
        red.Value = 42; Layout(view);
        Require(hex.Text == "#2A3ABC" && view.SelectedColor == "#2A3ABC", "RGB to HEX");
        palette.Children.Cast<Button>().First(b => b.ToolTip?.ToString() == "#9ED8F4").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Layout(view);
        Require(view.SelectedColor == "#9ED8F4" && hex.Text == "#9ED8F4", "preset");
        Require(ReadColor(((Border)view.FindName("SelectedSwatch")).Background) == Color.FromRgb(158,216,244), "swatch");
        foreach (double dpi in new[] { 96, 144, 192 }) Render(view, dpi);
        var buttons = Descendants(view).OfType<Button>().ToArray();
        buttons.First(b => b.Content?.ToString() == "Theme default").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Layout(view);
        Require(view.SelectedColor == OsdOptions.ThemeColor && hex.Text == "#FFFFFF", "theme reset");
        int accepted = 0, canceled = 0;
        view.AcceptRequested += (_, _) => accepted++;
        view.CancelRequested += (_, _) => canceled++;
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        buttons.First(b => b.Content?.ToString() == "Cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(accepted == 1 && canceled == 1, "apply and cancel events");
        Require(view.ActualWidth <= 400 && view.ActualHeight <= 600, "compact picker");
        Console.WriteLine("Picker: palette, invalid/valid HEX, RGB, swatches, reset, Apply/Cancel, 96/144/192 DPI.");
    }
}
