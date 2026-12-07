namespace Tallgrass.Core;

/// <summary>Task V200-25: mGBA's colour correction for Game Boy Color and Advance screens (the colours the real LCD showed).</summary>
public enum ColourCorrection
{
    Off,
    On,
}

/// <summary>Task V200-25: mGBA's interframe blending (mixes each frame with the last, as the slow handheld LCD did).</summary>
public enum FrameBlending
{
    Off,
    Simple,
    Smart,
    LcdGhosting,
    LcdGhostingFast,
}

/// <summary>Task V200-25: how a Game Boy / Color / Advance picture fills the window. WholePixels (the plan's "Integer"; CA1720 forbids that name) is today's look.</summary>
public enum ScaleMode
{
    /// <summary>The largest whole-number scale that fits (today's look).</summary>
    WholePixels,

    /// <summary>The largest picture of the game's shape that fits, smoothly stretched.</summary>
    Fit,

    /// <summary>The same size as Fit, drawn sharp: scaled up by whole pixels first, then smoothed down to fit.</summary>
    SharpBilinear,
}

/// <summary>Task V200-25: one system's handheld look. The default is today's picture (nothing sent to the core).</summary>
public sealed record HandheldLookChoice(ColourCorrection Colour = ColourCorrection.Off, FrameBlending Blending = FrameBlending.Off, ScaleMode Scale = ScaleMode.WholePixels)
{
    public static HandheldLookChoice Default { get; } = new();
}

/// <summary>Task V200-25: maps a <see cref="HandheldLookChoice"/> to the pinned mGBA core's option keys (strings checked in the
/// mgba_libretro.dll by HandheldLookTests). An Off choice sends no pair, so the core keeps its own default. The Player sends
/// these since V200-25b (PlaySession; never for a printer, DS, 3DS or link session).</summary>
public static class HandheldLook
{
    public const string ColourKey = "mgba_color_correction";
    public const string BlendingKey = "mgba_interframe_blending";

    /// <summary>True since V200-25b: the Player reads the look, so the Settings card is shown (it stayed hidden while false).</summary>
    public static bool PlayerReadsLook => true;

    private static readonly IReadOnlyDictionary<string, string> NoOptions = new Dictionary<string, string>();

    /// <summary>True for the systems mGBA plays (Game Boy, Color, Advance).</summary>
    public static bool HasLook(GameSystem system) =>
        system is GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance;

    /// <summary>True when the LCD pass draws: the effective filter (a game override counts) is the LCD grid.</summary>
    public static bool LcdEffect(HandheldFilter effective) => effective == HandheldFilter.Lcd;

    /// <summary>The core options a choice sends. Colour correction only for Color (GBC) and Advance (GBA); a Game Boy keeps its palette
    /// feature. DS and 3DS get nothing; nor does the Game Boy Printer session (<paramref name="printerCore"/>: gambatte has no mGBA keys).</summary>
    public static IReadOnlyDictionary<string, string> CoreOptions(GameSystem system, HandheldLookChoice choice, bool printerCore = false)
    {
        ArgumentNullException.ThrowIfNull(choice);
        if (!HasLook(system) || printerCore)
        {
            return NoOptions;
        }

        var options = new Dictionary<string, string>();
        var colour = choice.Colour == ColourCorrection.On
            ? system switch
            {
                GameSystem.GameBoyAdvance => "GBA",
                GameSystem.GameBoyColor => "GBC",
                _ => null,
            }
            : null;
        if (colour is not null)
        {
            options[ColourKey] = colour;
        }

        var blending = choice.Blending switch
        {
            FrameBlending.Simple => "mix",
            FrameBlending.Smart => "mix_smart",
            FrameBlending.LcdGhosting => "lcd_ghosting",
            FrameBlending.LcdGhostingFast => "lcd_ghosting_fast",
            _ => null,
        };
        if (blending is not null)
        {
            options[BlendingKey] = blending;
        }

        return options.Count == 0 ? NoOptions : options;
    }

    public static string Label(ColourCorrection colour) => colour == ColourCorrection.On ? "On" : "Off";

    public static string Label(FrameBlending blending) => blending switch
    {
        FrameBlending.Simple => "Mix",
        FrameBlending.Smart => "Smart",
        FrameBlending.LcdGhosting => "LCD ghosting",
        FrameBlending.LcdGhostingFast => "LCD ghosting (fast)",
        _ => "Off",
    };

    public static string Label(ScaleMode scale) => scale switch
    {
        ScaleMode.Fit => "Fill",
        ScaleMode.SharpBilinear => "Sharp fill",
        _ => "Whole pixels",
    };

    /// <summary>One line for the Player's "display:" log line.</summary>
    public static string Label(HandheldLookChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        return $"colour {Label(choice.Colour)}, blending {Label(choice.Blending)}, scale {Label(choice.Scale)}";
    }
}
