using VoicemeeterOsdProgram.Options;
using VoicemeeterOsdProgram.Types;
using Xunit;

public class PopupAppearanceTests
{
    [Fact]
    public void OldConfigAndInvalidOptionsUseOriginalDefaults()
    {
        var o = new OsdOptions();
        o.FromDict(new() { ["Scale"] = "1.5" });
        Assert.Equal(PopupTheme.Original, o.PopupTheme);
        Assert.Equal(PopupCorners.Original, o.PopupCorners);
        Assert.Equal(OsdOptions.ThemeColor, o.PopupOutlineColor);
        Assert.Equal(OsdOptions.ThemeColor, o.PopupFaderColor);
        Assert.Equal(1.5, o.Scale);
        o.PopupTheme = PopupTheme.Black;
        o.PopupCorners = PopupCorners.Square;
        o.FromDict(new() { ["PopupTheme"] = "unknown", ["PopupCorners"] = "42" });
        Assert.Equal(PopupTheme.Original, o.PopupTheme);
        Assert.Equal(PopupCorners.Original, o.PopupCorners);
    }

    [Fact]
    public void SettingsRoundTripIndependently()
    {
        var input = new OsdOptions { PopupTheme = PopupTheme.White, PopupCorners = PopupCorners.Square, Scale = 1.5, PopupOutlineColor = "#123abc", PopupFaderColor = "#FEDCBA" };
        var output = new OsdOptions();
        output.FromDict(input.ToDict().ToDictionary(x => x.Key, x => x.Value));
        Assert.Equal(input.PopupTheme, output.PopupTheme);
        Assert.Equal(input.PopupCorners, output.PopupCorners);
        Assert.Equal(input.Scale, output.Scale);
        Assert.Equal("#123ABC", output.PopupOutlineColor);
        Assert.Equal("#FEDCBA", output.PopupFaderColor);
    }

    [Fact]
    public void ColorOverridesAreValidatedAndResetIndependently()
    {
        var options = new OsdOptions { PopupOutlineColor = "#FFFFFF", PopupFaderColor = "#123456" };
        options.PopupOutlineColor = "#00GG00";
        Assert.Equal(OsdOptions.ThemeColor, options.PopupOutlineColor);
        Assert.Equal("#123456", options.PopupFaderColor);
        options.PopupFaderColor = "Theme";
        Assert.Equal(OsdOptions.ThemeColor, options.PopupFaderColor);
        options.PopupFaderColor = "#12345678";
        Assert.Equal(OsdOptions.ThemeColor, options.PopupFaderColor);
    }
}
