using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VoicemeeterOsdProgram.Types;

namespace VoicemeeterOsdProgram.Options;

// Snapshots affect appearance only, never mixer values, placement, HDR or behavior.
public sealed record PopupPreset(string Name, PopupTheme Theme, PopupCorners Corners,
    PopupFaderStyle FaderStyle, PopupIconStyle IconStyle, string Background, string Outline,
    string Fader, double Scale, double Opacity, double BorderThickness)
{
    public static PopupPreset Capture(string name, OsdOptions o) => new(name, o.PopupTheme,
        o.PopupCorners, o.PopupFaderStyle, o.PopupIconStyle, o.PopupBackgroundColor,
        o.PopupOutlineColor, o.PopupFaderColor, o.Scale, o.BackgroundOpacity, o.BorderThickness);

    public void Apply(OsdOptions o)
    {
        o.PopupTheme = Theme;
        o.PopupCorners = Corners;
        o.PopupFaderStyle = FaderStyle;
        o.PopupIconStyle = IconStyle;
        o.PopupBackgroundColor = Background;
        o.PopupOutlineColor = Outline;
        o.PopupFaderColor = Fader;
        o.Scale = Scale;
        o.BackgroundOpacity = Opacity;
        o.BorderThickness = BorderThickness;
    }

    internal bool IsValid() => !string.IsNullOrWhiteSpace(Name) && Name.Length <= 40 &&
        !Name.Any(char.IsControl) && Enum.IsDefined(Theme) && Enum.IsDefined(Corners) &&
        Enum.IsDefined(FaderStyle) && Enum.IsDefined(IconStyle) &&
        ValidColor(Background) && ValidColor(Outline) && ValidColor(Fader) &&
        Scale is >= 0.5 and <= 2 && Opacity is >= 0 and <= 1 && BorderThickness is >= 0 and <= 4;

    private static bool ValidColor(string color) => color == OsdOptions.ThemeColor ||
        (color is not null && OsdOptions.NormalizeColor(color) != OsdOptions.ThemeColor);
}

public static class PopupPresetCodec
{
    private sealed record Document(int Version, PopupPreset[] Presets);
    public const int Limit = 20;
    // Base64 keeps the versioned payload a single INI-safe value.
    public static string Encode(IEnumerable<PopupPreset> presets)
    {
        var items = presets.Where(p => p is not null && p.IsValid())
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Take(Limit).ToArray();
        return items.Length == 0 ? "" : Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new Document(1, items)));
    }

    public static PopupPreset[] Decode(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 65536) return Array.Empty<PopupPreset>();
        try
        {
            var document = JsonSerializer.Deserialize<Document>(Convert.FromBase64String(value));
            if (document?.Version != 1 || document.Presets is null) return Array.Empty<PopupPreset>();
            return document.Presets.Where(p => p is not null && p.IsValid())
                .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Take(Limit).ToArray();
        }
        catch (Exception e) when (e is FormatException or JsonException or NotSupportedException)
        { return Array.Empty<PopupPreset>(); }
    }

    public static string Normalize(string value) => Encode(Decode(value));
}
