using VoicemeeterOsdProgram.Options;
using VoicemeeterOsdProgram.Types;
using Xunit;

public class PopupAppearanceV2Tests
{
    [Fact]
    public void LegacyConfigRetainsAllExistingAppearanceChoices()
    {
        var o = new OsdOptions();
        o.FromDict(new() { ["PopupTheme"] = "Black", ["PopupCorners"] = "Square",
            ["PopupOutlineColor"] = "#123456", ["PopupFaderColor"] = "#ABCDEF", ["Scale"] = "1.5" });
        Assert.Equal(PopupTheme.Black, o.PopupTheme);
        Assert.Equal(PopupCorners.Square, o.PopupCorners);
        Assert.Equal(PopupFaderStyle.Classic, o.PopupFaderStyle);
        Assert.Equal(PopupIconStyle.Classic, o.PopupIconStyle);
        Assert.Equal("#123456", o.PopupOutlineColor);
        Assert.Equal("#ABCDEF", o.PopupFaderColor);
        Assert.Equal(OsdOptions.ThemeColor, o.PopupBackgroundColor);
        Assert.Equal(1.5, o.Scale);
    }

    [Fact]
    public void ExplicitThemeSelectionResetsColorsAndStylesButKeepsBehavior()
    {
        var o = new OsdOptions { PopupOutlineColor = "#FFFFFF", PopupFaderColor = "#123456",
            PopupBackgroundColor = "#333333", Scale = 1.5, UseHdrFriendlyOpaqueRenderer = true,
            BackgroundOpacity = 0.6, DurationMs = 8500, IsInteractable = true };
        PopupAppearance.SelectTheme(o, PopupTheme.GtaVI);
        Assert.Equal(PopupTheme.GtaVI, o.PopupTheme);
        Assert.Equal(PopupCorners.Rounded, o.PopupCorners);
        Assert.Equal(PopupFaderStyle.Modern, o.PopupFaderStyle);
        Assert.Equal(PopupIconStyle.Filled, o.PopupIconStyle);
        Assert.Equal(OsdOptions.ThemeColor, o.PopupOutlineColor);
        Assert.Equal(OsdOptions.ThemeColor, o.PopupFaderColor);
        Assert.Equal(OsdOptions.ThemeColor, o.PopupBackgroundColor);
        Assert.Equal(1.5, o.Scale);
        Assert.Equal(0.6, o.BackgroundOpacity);
        Assert.Equal(8500u, o.DurationMs);
        Assert.True(o.UseHdrFriendlyOpaqueRenderer && o.IsInteractable);
    }

    [Fact]
    public void CuratedThemeLocksOnlyBackdrop()
    {
        var o = new OsdOptions { PopupTheme = PopupTheme.GtaVI, PopupBackgroundColor = "#FFFFFF",
            PopupOutlineColor = "#123456", PopupFaderColor = "#ABCDEF" };
        Assert.True(PopupAppearance.HasCuratedBackground(o.PopupTheme));
        Assert.Equal(PopupAppearance.DefaultBackgroundColor(o.PopupTheme), PopupAppearance.EffectiveBackgroundColor(o));
        Assert.Equal("#123456", PopupAppearance.EffectiveOutlineColor(o));
        Assert.Equal("#ABCDEF", PopupAppearance.EffectiveFaderColor(o));
        o.PopupTheme = PopupTheme.Original;
        Assert.Equal("#FFFFFF", PopupAppearance.EffectiveBackgroundColor(o));
    }

    [Fact]
    public void PresetRoundTripThroughConfigAndApplyPreservesNonAppearance()
    {
        var o = new OsdOptions { PopupTheme = PopupTheme.GtaVI, PopupFaderStyle = PopupFaderStyle.Slim,
            PopupIconStyle = PopupIconStyle.Classic, PopupCorners = PopupCorners.Square, PopupOutlineColor = "#FEDCBA",
            PopupBackgroundColor = "#222222", Scale = 1.5, BackgroundOpacity = 0.8, BorderThickness = 2,
            UseHdrFriendlyOpaqueRenderer = true };
        var preset = PopupPreset.Capture("My setup; 1=🎮", o);
        o.PopupPresets = PopupPresetCodec.Encode(new[] { preset, preset with { Name = "my setup; 1=🎮" } });
        var restored = new OsdOptions();
        restored.FromDict(o.ToDict().ToDictionary(x => x.Key, x => x.Value));
        Assert.Equal(preset, Assert.Single(PopupPresetCodec.Decode(restored.PopupPresets)));
        var target = new OsdOptions { DurationMs = 1337, DisplayIndex = 2 };
        preset.Apply(target);
        Assert.Equal(preset, PopupPreset.Capture(preset.Name, target));
        Assert.False(target.UseHdrFriendlyOpaqueRenderer);
        Assert.Equal(1337u, target.DurationMs);
        Assert.Equal(2u, target.DisplayIndex);
    }

    [Fact]
    public void InvalidStylesAndMalformedPresetsFailSafely()
    {
        var o = new OsdOptions();
        o.FromDict(new() { ["PopupFaderStyle"] = "99", ["PopupIconStyle"] = "broken", ["PopupPresets"] = "not-json" });
        Assert.Equal(PopupFaderStyle.Classic, o.PopupFaderStyle);
        Assert.Equal(PopupIconStyle.Classic, o.PopupIconStyle);
        Assert.Empty(PopupPresetCodec.Decode(o.PopupPresets));
        Assert.Empty(PopupPresetCodec.Decode(PopupPresetCodec.Encode(new[] { PopupPreset.Capture("Bad", o) with { Scale = 9 } })));
    }
}
