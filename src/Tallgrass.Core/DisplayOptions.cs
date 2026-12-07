namespace Tallgrass.Core;

/// <summary>Task V19-5: the screen filter for Game Boy, Game Boy Color and Game Boy Advance games. None is the game exactly as the core
/// draws it; the others only add a dark overlay on top of the finished picture (render only, never the core's output or a save).</summary>
public enum HandheldFilter
{
    None,

    /// <summary>A fine dark grid between the game's pixels, like the cells of a handheld LCD.</summary>
    Lcd,

    /// <summary>A dark line under every row of game pixels, like the scanlines of a CRT television.</summary>
    Crt,
}

/// <summary>Task V19-5: how a DS or 3DS screen is stretched to the window. Sharp keeps hard pixel edges (the default and today's look);
/// Smooth blends neighbouring pixels.</summary>
public enum ScreenSmoothing
{
    Sharp,
    Smooth,
}

/// <summary>Task V183-5: how hard a 3DS game is drawn (Settings, Display, "3DS quality"). Balanced is first so an old prefs file
/// without the field reads it, and Balanced sets exactly what every 3DS game had before the choice existed.</summary>
public enum ThreeDsQuality
{
    Balanced,

    /// <summary>Faster: accurate shader maths off and frame skip on, for a weaker PC.</summary>
    Performance,

    /// <summary>Sharper: the 3D screens drawn at 2x.</summary>
    Quality,
}

/// <summary>Task V19-5: the display choices, one per system (Settings, "Display"). Stored inside <see cref="AppPrefs"/>; the default is
/// the classic look everywhere, so a Classic player sees no change.</summary>
public sealed record DisplayPrefs
{
    public HandheldFilter GameBoy { get; init; }

    public HandheldFilter GameBoyColor { get; init; }

    public HandheldFilter GameBoyAdvance { get; init; }

    public ScreenSmoothing NintendoDS { get; init; }

    public ScreenSmoothing Nintendo3DS { get; init; }

    /// <summary>Task V183-5: the 3DS quality preset; a game's own Game performance choices win over it. Not written while Balanced.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public ThreeDsQuality Quality3ds { get; init; }

    /// <summary>Task V1201-3: the Game Boy screen palette name, or null for "as the game draws it". Not written while null, so an old
    /// or untouched file stays as it was.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PaletteGameBoy { get; init; }

    /// <summary>Task V1201-3: the Game Boy Color screen palette name (for Color games that can run in the original model), or null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? PaletteGameBoyColor { get; init; }

    /// <summary>Task V1201-4: the screen border name per system, or null for none. Not written while null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BorderGameBoy { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BorderGameBoyColor { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BorderGameBoyAdvance { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BorderNintendoDS { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? BorderNintendo3DS { get; init; }

    public string? BorderFor(GameSystem system) => system switch
    {
        GameSystem.GameBoy => BorderGameBoy,
        GameSystem.GameBoyColor => BorderGameBoyColor,
        GameSystem.GameBoyAdvance => BorderGameBoyAdvance,
        GameSystem.NintendoDS => BorderNintendoDS,
        GameSystem.Nintendo3DS => BorderNintendo3DS,
        _ => null,
    };

    /// <summary>Stores a border choice; None (or an unknown name) goes back to null.</summary>
    public DisplayPrefs WithBorder(GameSystem system, string? name)
    {
        var stored = ScreenBorders.Find(name)?.Name;
        return system switch
        {
            GameSystem.GameBoy => this with { BorderGameBoy = stored },
            GameSystem.GameBoyColor => this with { BorderGameBoyColor = stored },
            GameSystem.GameBoyAdvance => this with { BorderGameBoyAdvance = stored },
            GameSystem.NintendoDS => this with { BorderNintendoDS = stored },
            GameSystem.Nintendo3DS => this with { BorderNintendo3DS = stored },
            _ => this,
        };
    }

    public string? PaletteFor(GameSystem system) => system switch
    {
        GameSystem.GameBoy => PaletteGameBoy,
        GameSystem.GameBoyColor => PaletteGameBoyColor,
        _ => null,
    };

    /// <summary>Stores a palette choice; None (or an unknown name) goes back to null.</summary>
    public DisplayPrefs WithPalette(GameSystem system, string? name)
    {
        var stored = GbPalettes.Find(name)?.Name;
        return system switch
        {
            GameSystem.GameBoy => this with { PaletteGameBoy = stored },
            GameSystem.GameBoyColor => this with { PaletteGameBoyColor = stored },
            _ => this,
        };
    }

    public HandheldFilter FilterFor(GameSystem system) => system switch
    {
        GameSystem.GameBoy => GameBoy,
        GameSystem.GameBoyColor => GameBoyColor,
        GameSystem.GameBoyAdvance => GameBoyAdvance,
        _ => HandheldFilter.None,
    };

    public ScreenSmoothing SmoothingFor(GameSystem system) => system switch
    {
        GameSystem.NintendoDS => NintendoDS,
        GameSystem.Nintendo3DS => Nintendo3DS,
        _ => ScreenSmoothing.Sharp,
    };

    public DisplayPrefs WithFilter(GameSystem system, HandheldFilter filter) => system switch
    {
        GameSystem.GameBoy => this with { GameBoy = filter },
        GameSystem.GameBoyColor => this with { GameBoyColor = filter },
        GameSystem.GameBoyAdvance => this with { GameBoyAdvance = filter },
        _ => this,
    };

    public DisplayPrefs WithSmoothing(GameSystem system, ScreenSmoothing smoothing) => system switch
    {
        GameSystem.NintendoDS => this with { NintendoDS = smoothing },
        GameSystem.Nintendo3DS => this with { Nintendo3DS = smoothing },
        _ => this,
    };

    public DisplayPrefs WithQuality3ds(ThreeDsQuality quality) => this with { Quality3ds = quality };

    /// <summary>Task V200-25: the handheld look per system (Game Boy, Color, Advance), as <c>{"GameBoyAdvance": {"Colour": "On",
    /// "Blending": "Smart", "Scale": "SharpBilinear"}}</c>. Kept as raw JSON so any value parses: a bad name, type or number reads as
    /// that field's default (<see cref="LookFor"/>) and never quarantines app-prefs.json. Not written while null (every look default).
    /// Plural: a property named HandheldLook would hide the <see cref="HandheldLook"/> class inside this record.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public System.Text.Json.JsonElement? HandheldLooks { get; init; }

    /// <summary>Task V200-25: the stored look for a system; the default (today's picture) for anything missing or unreadable.</summary>
    public HandheldLookChoice LookFor(GameSystem system)
    {
        if (!HandheldLook.HasLook(system) || HandheldLooks is not { ValueKind: System.Text.Json.JsonValueKind.Object } looks ||
            !looks.TryGetProperty(system.ToString(), out var entry) || entry.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            return HandheldLookChoice.Default;
        }

        return new HandheldLookChoice(
            ReadLookField(entry, nameof(HandheldLookChoice.Colour), ColourCorrection.Off),
            ReadLookField(entry, nameof(HandheldLookChoice.Blending), FrameBlending.Off),
            ReadLookField(entry, nameof(HandheldLookChoice.Scale), ScaleMode.WholePixels));
    }

    /// <summary>Task V200-25: stores a system's look (names, not numbers); a default look removes the system's entry, and no entry
    /// left goes back to null. DS and 3DS are ignored.</summary>
    public DisplayPrefs WithLook(GameSystem system, HandheldLookChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        if (!HandheldLook.HasLook(system))
        {
            return this;
        }

        var stored = new SortedDictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var each in new[] { GameSystem.GameBoy, GameSystem.GameBoyColor, GameSystem.GameBoyAdvance })
        {
            var look = each == system ? choice : LookFor(each);
            if (look != HandheldLookChoice.Default)
            {
                stored[each.ToString()] = new Dictionary<string, string>
                {
                    [nameof(HandheldLookChoice.Colour)] = look.Colour.ToString(),
                    [nameof(HandheldLookChoice.Blending)] = look.Blending.ToString(),
                    [nameof(HandheldLookChoice.Scale)] = look.Scale.ToString(),
                };
            }
        }

        return this with { HandheldLooks = stored.Count == 0 ? null : System.Text.Json.JsonSerializer.SerializeToElement(stored) };
    }

    /// <summary>A defined enum name (any case) or number, else <paramref name="fallback"/>.</summary>
    private static T ReadLookField<T>(System.Text.Json.JsonElement entry, string name, T fallback)
        where T : struct, Enum
    {
        if (!entry.TryGetProperty(name, out var value))
        {
            return fallback;
        }

        if (value.ValueKind == System.Text.Json.JsonValueKind.String)
        {
            var text = value.GetString();
            return text is not null && !text.Any(c => char.IsDigit(c) || c == ',') && Enum.TryParse<T>(text, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
                ? parsed
                : fallback;
        }

        if (value.ValueKind == System.Text.Json.JsonValueKind.Number && value.TryGetInt32(out var number))
        {
            var cast = (T)Enum.ToObject(typeof(T), number);
            return Enum.IsDefined(cast) ? cast : fallback;
        }

        return fallback;
    }
}

/// <summary>One dark rectangle of a filter overlay, in window pixels. <see cref="Alpha"/> is how dark (0 clear, 255 black).</summary>
public readonly record struct OverlayRect(float X, float Y, float W, float H, byte Alpha);

/// <summary>Task V19-5: the geometry of the LCD and CRT overlays, kept here so tests can check it without a window.</summary>
public static class DisplayFilter
{
    public const byte LcdAlpha = 90;
    public const byte CrtAlpha = 110;

    public static string Label(HandheldFilter filter) => filter switch
    {
        HandheldFilter.Lcd => "LCD grid",
        HandheldFilter.Crt => "CRT scanlines",
        _ => "None",
    };

    public static string Label(ScreenSmoothing smoothing) => smoothing == ScreenSmoothing.Smooth ? "Smooth" : "Sharp pixels";

    public static string Label(ThreeDsQuality quality) => quality switch
    {
        ThreeDsQuality.Performance => "Performance",
        ThreeDsQuality.Quality => "Quality",
        _ => "Balanced",
    };

    /// <summary>The dark rectangles that make <paramref name="filter"/> from a game picture of <paramref name="srcW"/> x
    /// <paramref name="srcH"/> pixels drawn at a whole-number <paramref name="scale"/> with its top-left corner at (<paramref name="x"/>,
    /// <paramref name="y"/>). Empty for None, and below 2x where there is no room between the game's pixels to draw into.</summary>
    public static IReadOnlyList<OverlayRect> Overlay(HandheldFilter filter, int srcW, int srcH, int scale, float x, float y)
    {
        if (filter == HandheldFilter.None || scale < 2 || srcW <= 0 || srcH <= 0)
        {
            return [];
        }

        var fullW = (float)srcW * scale;
        var fullH = (float)srcH * scale;
        var rects = new List<OverlayRect>();
        if (filter == HandheldFilter.Crt)
        {
            var thick = Math.Max(1, scale / 3);
            for (var row = 0; row < srcH; row++)
            {
                rects.Add(new OverlayRect(x, y + (row * scale) + scale - thick, fullW, thick, CrtAlpha));
            }

            return rects;
        }

        var line = Math.Max(1, scale / 4);
        for (var col = 0; col < srcW; col++)
        {
            rects.Add(new OverlayRect(x + (col * scale) + scale - line, y, line, fullH, LcdAlpha));
        }

        for (var row = 0; row < srcH; row++)
        {
            rects.Add(new OverlayRect(x, y + (row * scale) + scale - line, fullW, line, LcdAlpha));
        }

        return rects;
    }
}
