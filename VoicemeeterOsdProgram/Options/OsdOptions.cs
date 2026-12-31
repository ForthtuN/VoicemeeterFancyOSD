using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using VoicemeeterOsdProgram.Types;

namespace VoicemeeterOsdProgram.Options;

public class OsdOptions : OsdOptionsBase
{
    private bool m_dontShowIfVoicemeeterVisible = true;
    private bool m_isInteractable = false;
    private double m_scale = 1;
    private uint m_durationMs = 2000;
    private double m_backgroundOpacity = 0.9;
    private double m_borderThickness = 1;
    private bool m_animationsEnabled = true;
    private bool m_waitForVmInit = true;
    private ImmutableHashSet<StripElements> m_alwaysShowElements = ImmutableHashSet.Create<StripElements>();
    private ImmutableHashSet<StripElements> m_neverShowElements = ImmutableHashSet.Create<StripElements>();
    private ImmutableHashSet<uint> m_ignoreStripsIndexes = ImmutableHashSet.Create<uint>();

    private PopupTheme m_popupTheme = PopupTheme.Original;
    private PopupCorners m_popupCorners = PopupCorners.Original;

    public const string ThemeColor = "Theme";
    private string m_popupOutlineColor = ThemeColor;
    private string m_popupFaderColor = ThemeColor;
    private string m_popupBackgroundColor = ThemeColor;
    private PopupFaderStyle m_popupFaderStyle;
    private PopupIconStyle m_popupIconStyle;
    private string m_popupPresets = "";

    [Description("Popup background color: Theme or #RRGGBB; curated themes always use their own background")]
    public string PopupBackgroundColor
    {
        get => m_popupBackgroundColor;
        set { var valid = NormalizeColor(value); HandlePropertyChange(ref m_popupBackgroundColor, ref valid, (EventHandler<string>)null); }
    }

    public PopupFaderStyle PopupFaderStyle
    {
        get => m_popupFaderStyle;
        set { var valid = Enum.IsDefined(value) ? value : PopupFaderStyle.Classic; HandlePropertyChange(ref m_popupFaderStyle, ref valid, (EventHandler<PopupFaderStyle>)null); }
    }

    public PopupIconStyle PopupIconStyle
    {
        get => m_popupIconStyle;
        set { var valid = Enum.IsDefined(value) ? value : PopupIconStyle.Classic; HandlePropertyChange(ref m_popupIconStyle, ref valid, (EventHandler<PopupIconStyle>)null); }
    }

    [Description("Versioned saved appearance presets; managed by the My Presets UI")]
    public string PopupPresets
    {
        get => m_popupPresets;
        set { var valid = PopupPresetCodec.Normalize(value); HandlePropertyChange(ref m_popupPresets, ref valid, (EventHandler<string>)null); }
    }

    [Description("Popup outline color: Theme or #RRGGBB")]
    public string PopupOutlineColor
    {
        get => m_popupOutlineColor;
        set { var valid = NormalizeColor(value); HandlePropertyChange(ref m_popupOutlineColor, ref valid, (EventHandler<string>)null); }
    }

    [Description("Fader color at or below 0 dB: Theme or #RRGGBB")]
    public string PopupFaderColor
    {
        get => m_popupFaderColor;
        set { var valid = NormalizeColor(value); HandlePropertyChange(ref m_popupFaderColor, ref valid, (EventHandler<string>)null); }
    }

    internal static string NormalizeColor(string value)
    {
        value = value?.Trim();
        if (value is null || value.Length != 7 || value[0] != '#') return ThemeColor;
        foreach (char c in value.AsSpan(1))
            if (!Uri.IsHexDigit(c)) return ThemeColor;
        return value.ToUpperInvariant();
    }

    public PopupTheme PopupTheme
    {
        get => m_popupTheme;
        set { var valid = Enum.IsDefined(value) ? value : PopupTheme.Original; HandlePropertyChange(ref m_popupTheme, ref valid, (EventHandler<PopupTheme>)null); }
    }

    public PopupCorners PopupCorners
    {
        get => m_popupCorners;
        set { var valid = Enum.IsDefined(value) ? value : PopupCorners.Original; HandlePropertyChange(ref m_popupCorners, ref valid, (EventHandler<PopupCorners>)null); }
    }

    [Description("Dont show OSD if Voicemeeter's window is visible (and not obstructed) or is active window")]
    public bool DontShowIfVoicemeeterVisible 
    {
        get => m_dontShowIfVoicemeeterVisible;
        set => HandlePropertyChange(ref m_dontShowIfVoicemeeterVisible, ref value, DontShowIfVoicemeeterVisibleChanged);
    }

    [Description("User can interact with UI elements in OSD (Gain Fader, Mute, Mono, etc)")]
    public bool IsInteractable 
    {
        get => m_isInteractable;
        set => HandlePropertyChange(ref m_isInteractable, ref value, IsInteractableChanged);
    }

    private bool m_useHdrFriendlyOpaqueRenderer;
    [Description("Experimental HDR-friendly opaque popup for passive OSD; restart required")]
    public bool UseHdrFriendlyOpaqueRenderer
    {
        get => m_useHdrFriendlyOpaqueRenderer;
        set => HandlePropertyChange(ref m_useHdrFriendlyOpaqueRenderer, ref value, (EventHandler<bool>)null);
    }

    [Description("Scale of OSD. Maximum: 2, minimum: 0.5")]
    public double Scale
    {
        get => m_scale;
        set
        {
            if (double.IsNaN(value)) return;
            const double min = 0.5;
            const double max = 2;
            if (value < min)
            {
                value = min;
            }
            if (value > max)
            {
                value = max;
            }
            HandlePropertyChange(ref m_scale, ref value, ScaleChanged);
        }
    }

    [Description("How long OSD is displayed (in milliseconds)")]
    public uint DurationMs
    {
        get => m_durationMs;
        set => HandlePropertyChange(ref m_durationMs, ref value, DurationMsChanged);
    }

    [Description("From 0.0 to 1.0. The recommended is 0.8 - 0.95")]
    public double BackgroundOpacity
    {
        get => m_backgroundOpacity;
        set
        {
            if (double.IsNaN(value)) return;
            if (value < 0)
            {
                value = 0;
            }
            else if (value > 1)
            {
                value = 1;
            }
            HandlePropertyChange(ref m_backgroundOpacity, ref value, BackgroundOpacityChanged);
        }
    }

    [Description("From 0 to 4.0")]
    public double BorderThickness
    {
        get => m_borderThickness;
        set
        {
            if (double.IsNaN(value)) return;
            if (value < 0)
            {
                value = 0;
            }
            else if (value > 4)
            {
                value = 4;
            }
            HandlePropertyChange(ref m_borderThickness, ref value, BorderThicknessChanged);
        }
    }

    [Description("Enable animations for elements of OSD (Buttons, Faders)")]
    public bool AnimationsEnabled
    {
        get => m_animationsEnabled;
        set => HandlePropertyChange(ref m_animationsEnabled, ref value, AnimationsEnabledChanged);
    }

    [Description("When Voicemeeter is launched it may report changes for a few seconds, it will trigger OSD to show up. This option prevents it.")]
    public bool WaitForVoicemeeterInitialization
    {
        get => m_waitForVmInit;
        set => HandlePropertyChange(ref m_waitForVmInit, ref value, WaitForVoicemeeterInitializationChanged);
    }

    [Description("Always show these elements on any Strip change. Multiple values separated by commas. Example: AlwaysShowElements = Mute, Buses")]
    public ImmutableHashSet<StripElements> AlwaysShowElements
    {
        get => m_alwaysShowElements;
        set
        {
            HandlePropertyChange(ref m_alwaysShowElements, ref value, AlwaysShowElementsChanged);
        }
    }

    [Description($"Never show these elements on any Strip change, prioritized over {nameof(AlwaysShowElements)}. Multiple values separated by commas. Example: NeverShowElements = Mute, Buses")]
    public ImmutableHashSet<StripElements> NeverShowElements
    {
        get => m_neverShowElements;
        set
        {
            HandlePropertyChange(ref m_neverShowElements, ref value, NeverShowElementsChanged);
        }
    }

    [Description("Dont show changes from Inputs or Outputs with these indexes. Numbering is zero-based. Multiple value separated by commas. Example: IgnoreStripsIndexes = 0, 5, 12")]
    public ImmutableHashSet<uint> IgnoreStripsIndexes
    {
        get => m_ignoreStripsIndexes;
        set => HandlePropertyChange(ref m_ignoreStripsIndexes, ref value, IgnoreStripsIndexesChanged);
    }

    public override IEnumerable<KeyValuePair<string, string>> ToDict() => ToDictAllTypes();

    public override void FromDict(Dictionary<string, string> dict) => FromDictAllTypes(dict);

    public override bool TryParseFrom(string toPropertyName, string fromVal)
    {
        switch (toPropertyName)
        {
            case nameof(PopupTheme):
                PopupTheme = Enum.TryParse<PopupTheme>(fromVal, true, out var theme) ? theme : PopupTheme.Original;
                return true;
            case nameof(PopupFaderStyle):
                PopupFaderStyle = Enum.TryParse<PopupFaderStyle>(fromVal, true, out var faderStyle) ? faderStyle : PopupFaderStyle.Classic;
                return true;
            case nameof(PopupIconStyle):
                PopupIconStyle = Enum.TryParse<PopupIconStyle>(fromVal, true, out var iconStyle) ? iconStyle : PopupIconStyle.Classic;
                return true;
            case nameof(PopupCorners):
                PopupCorners = Enum.TryParse<PopupCorners>(fromVal, true, out var corners) ? corners : PopupCorners.Original;
                return true;
            case nameof(AlwaysShowElements):
                AlwaysShowElements = ParseEnumerableFrom<StripElements>(fromVal, ",").ToImmutableHashSet();
                return true;
            case nameof(NeverShowElements):
                NeverShowElements = ParseEnumerableFrom<StripElements>(fromVal, ",").ToImmutableHashSet();
                return true;
            case nameof(IgnoreStripsIndexes):
                IgnoreStripsIndexes = ParseEnumerableFrom<uint>(fromVal, ",").ToImmutableHashSet();
                return true;
            default:
                return base.TryParseFrom(toPropertyName, fromVal);
        }
    }

    public override bool TryParseTo(string fromPropertyName, out string toVal)
    {
        // for decimals and floats use toVal = string.Join(", ", arr.Select(e => e.ToString(CultureInfo.InvariantCulture)));
        switch (fromPropertyName)
        {
            case nameof(AlwaysShowElements):
                toVal = string.Join(", ", AlwaysShowElements);
                return true;
            case nameof(NeverShowElements):
                toVal = string.Join(", ", NeverShowElements);
                return true;
            case nameof(IgnoreStripsIndexes):
                toVal = string.Join(", ", IgnoreStripsIndexes);
                return true;
            default:
                return base.TryParseTo(fromPropertyName, out toVal);
        }
    }

    public event EventHandler<bool> DontShowIfVoicemeeterVisibleChanged;
    public event EventHandler<bool> IsInteractableChanged;
    public event EventHandler<double> ScaleChanged;
    public event EventHandler<uint> DurationMsChanged;
    public event EventHandler<double> BackgroundOpacityChanged;
    public event EventHandler<double> BorderThicknessChanged;
    public event EventHandler<bool> AnimationsEnabledChanged;
    public event EventHandler<bool> WaitForVoicemeeterInitializationChanged;
    public event EventHandler<ImmutableHashSet<StripElements>> AlwaysShowElementsChanged;
    public event EventHandler<ImmutableHashSet<StripElements>> NeverShowElementsChanged;
    public event EventHandler<ImmutableHashSet<uint>> IgnoreStripsIndexesChanged;
}
