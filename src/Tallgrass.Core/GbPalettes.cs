namespace Tallgrass.Core;

/// <summary>Task V1201-3: one of our own four-colour Game Boy screen palettes, light to dark. Original colour sets, not a copy of any
/// console, game or franchise. Colours are 0xRRGGBB.</summary>
public sealed record GbPalette(string Name, uint Lightest, uint Light, uint Dark, uint Darkest)
{
    public IReadOnlyList<uint> Colours => [Lightest, Light, Dark, Darkest];
}

/// <summary>Task V1201-3: the six palettes, the choice names, and the pure frame remap the Player runs before the texture upload (render
/// only: never the core's own state, a save, a save state or a screenshot of the core's frame).</summary>
public static class GbPalettes
{
    /// <summary>Stored name for "as the game draws it" (also what a missing or unknown name means).</summary>
    public const string None = "None";

    public static IReadOnlyList<GbPalette> All { get; } =
    [
        new("Meadow", 0xE0F0C8, 0x9CC878, 0x5C8C50, 0x1C3820),
        new("Slate", 0xE4E8EC, 0xA4B0BC, 0x5C6C80, 0x1C2430),
        new("Sand", 0xF4E8C8, 0xD0B880, 0x8C7040, 0x3C2C14),
        new("Berry", 0xF8E0EC, 0xD890B0, 0x8C4870, 0x301428),
        new("Tide", 0xDCF0F4, 0x84C0D0, 0x3C7C98, 0x10304C),
        new("Ember", 0xFCE8C8, 0xE8A058, 0xA4502C, 0x3C1810),
    ];

    /// <summary>The palette called <paramref name="name"/>, or null for None, null or a name this version does not know.</summary>
    public static GbPalette? Find(string? name) =>
        string.IsNullOrEmpty(name) ? null : All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    public static string Label(string? name) => Find(name)?.Name ?? "As the game draws it";

    /// <summary>The palette rows apply to Game Boy and Game Boy Color games only.</summary>
    public static bool HasPalette(GameSystem system) => system is GameSystem.GameBoy or GameSystem.GameBoyColor;

    /// <summary>True for a ROM that can run in the original Game Boy model: not a Game Boy Color only cartridge (header byte 0x143 =
    /// 0xC0). Gold and Silver (0x80, "GB compatible") and every Game Boy game qualify; Crystal does not.</summary>
    public static bool CanRunInOriginalModel(ReadOnlySpan<byte> rom) => rom.Length > 0x143 && rom[0x143] != 0xC0;

    /// <summary>The mGBA core options that make it draw four plain greys at 160x144 instead of an SGB or Color picture. Checked on
    /// Red (S430): exactly four colours, no border. Applied only when a palette is chosen, so a player with none sees no change.</summary>
    public static IReadOnlyList<(string Key, string Value)> CoreOptions { get; } =
    [
        ("mgba_gb_model", "Game Boy"),
        ("mgba_sgb_borders", "OFF"),
    ];

    /// <summary>Which of the four greys a colour is nearest to: 0 lightest .. 3 darkest (luma cut points between the core's four
    /// levels FF, AD, 52, 00).</summary>
    public static int Level(byte r, byte g, byte b)
    {
        var luma = ((r * 299) + (g * 587) + (b * 114)) / 1000;
        return luma >= 214 ? 0 : luma >= 128 ? 1 : luma >= 41 ? 2 : 3;
    }

    /// <summary>Writes <paramref name="dst"/> as <paramref name="src"/> with its four greys replaced by the palette's colours. Both
    /// buffers are <paramref name="pitch"/> x <paramref name="height"/> bytes in the core's pixel format (0 = 0RGB1555, 1 = XRGB8888,
    /// 2 = RGB565). <paramref name="src"/> is never changed.</summary>
    public static void Remap(ReadOnlySpan<byte> src, Span<byte> dst, int width, int height, int pitch, int pixelFormat, GbPalette palette)
    {
        var bytesPerPixel = pixelFormat == 1 ? 4 : 2;
        if (width <= 0 || height <= 0 || pitch < width * bytesPerPixel || src.Length < pitch * height || dst.Length < pitch * height)
        {
            src.CopyTo(dst);
            return;
        }

        Span<uint> target = stackalloc uint[4];
        for (var i = 0; i < 4; i++)
        {
            target[i] = Encode(palette.Colours[i], pixelFormat);
        }

        for (var y = 0; y < height; y++)
        {
            var row = y * pitch;
            for (var x = 0; x < width; x++)
            {
                var at = row + (x * bytesPerPixel);
                Decode(src, at, pixelFormat, out var r, out var g, out var b);
                var colour = target[Level(r, g, b)];
                dst[at] = (byte)colour;
                dst[at + 1] = (byte)(colour >> 8);
                if (bytesPerPixel == 4)
                {
                    dst[at + 2] = (byte)(colour >> 16);
                    dst[at + 3] = (byte)(colour >> 24);
                }
            }
        }
    }

    private static void Decode(ReadOnlySpan<byte> s, int at, int format, out byte r, out byte g, out byte b)
    {
        if (format == 1)
        {
            b = s[at];
            g = s[at + 1];
            r = s[at + 2];
            return;
        }

        int v = s[at] | (s[at + 1] << 8);
        if (format == 2)
        {
            r = (byte)(((v >> 11) & 31) * 255 / 31);
            g = (byte)(((v >> 5) & 63) * 255 / 63);
            b = (byte)((v & 31) * 255 / 31);
        }
        else
        {
            r = (byte)(((v >> 10) & 31) * 255 / 31);
            g = (byte)(((v >> 5) & 31) * 255 / 31);
            b = (byte)((v & 31) * 255 / 31);
        }
    }

    private static uint Encode(uint rgb, int format)
    {
        var r = (rgb >> 16) & 0xFF;
        var g = (rgb >> 8) & 0xFF;
        var b = rgb & 0xFF;
        return format switch
        {
            1 => b | (g << 8) | (r << 16),
            2 => ((r * 31 / 255) << 11) | ((g * 63 / 255) << 5) | (b * 31 / 255),
            _ => ((r * 31 / 255) << 10) | ((g * 31 / 255) << 5) | (b * 31 / 255),
        };
    }
}
