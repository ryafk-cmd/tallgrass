namespace Tallgrass.Core;

/// <summary>V200-19 H1 (look rule 11): the Gen 4 battle front pictures of a Diamond, Pearl, Platinum, HeartGold or SoulSilver ROM,
/// read from the player's own dump. The pictures live in one NARC (poketool/pokegra/pl_pokegra.narc in Platinum, pokegra.narc in
/// Diamond and Pearl, a/0/0/4 in HeartGold and SoulSilver), six files per National Dex number: back female, back male, front female,
/// front male, normal palette, shiny palette. A picture is a 4 bpp NCGR of two 80x80 frames side by side (160x80, row by row, not
/// tiled) whose pixel words are XOR-ed with a 16-bit LCG stream; the key is stored in a corner word that is always transparent
/// (the first word in Platinum and HGSS, the last in Diamond and Pearl), so decoding tries both directions and keeps the one that
/// leaves the most transparent pixels. <see cref="Load"/> returns null for anything else (a Gen 5 a/0/0/4 is LZ-packed and fails
/// the shape check).</summary>
public sealed class NdsPokemonSprites
{
    /// <summary>One frame of a DS battle picture.</summary>
    public const int FrameSize = 80;

    /// <summary>The Gen 3 front size: a DS picture whose drawing fits in it is cut to it, so a party mixes the two at one scale.</summary>
    public const int SmallSize = 64;

    public const int LastSpecies = 493;

    private const int FilesPerSpecies = 6, FrontFemale = 2, FrontMale = 3, NormalPalette = 4, ShinyPalette = 5;
    private const int SheetWidth = 2 * FrameSize, PixelBytes = SheetWidth * FrameSize / 2;

    private static readonly string[] Archives = ["poketool/pokegra/pl_pokegra.narc", "poketool/pokegra/pokegra.narc", "a/0/0/4"];

    private readonly byte[] _narc;

    private NdsPokemonSprites(byte[] narc) => _narc = narc;

    public static NdsPokemonSprites? Load(byte[] rom)
    {
        ArgumentNullException.ThrowIfNull(rom);
        try
        {
            if (rom.Length < 0x200)
            {
                return null;
            }

            foreach (var path in Archives)
            {
                if (NdsItemIcons.FileByPath(rom, path) is { } narc && NdsItemIcons.NarcCount(narc) >= (LastSpecies + 1) * FilesPerSpecies)
                {
                    var found = new NdsPokemonSprites(narc);
                    if (found.Sheet(1, FrontMale) is not null)
                    {
                        return found; // Bulbasaur's front reads: the archive has the expected shape
                    }
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidDataException)
        {
            // a damaged or unexpected ROM: no pictures
        }

        return null;
    }

    /// <summary>The species' front picture as RGBA with its side (64 when the drawing fits in 64x64, else 80), or null when the
    /// species is out of range or its files do not read.</summary>
    public (byte[] Rgba, int Size)? Front(int nationalSpecies, bool shiny = false)
    {
        if (nationalSpecies is < 1 or > LastSpecies)
        {
            return null;
        }

        try
        {
            var pixels = Sheet(nationalSpecies, FrontMale) ?? Sheet(nationalSpecies, FrontFemale);
            if (pixels is null || Palette(nationalSpecies, shiny) is not { } palette)
            {
                return null;
            }

            return Cut(Frame(pixels, palette));
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>The decoded 160x80 pixel bytes (two pixels per byte, low nibble first) of one species file, or null.</summary>
    private byte[]? Sheet(int species, int which)
    {
        if (NdsItemIcons.NarcFile(_narc, species * FilesPerSpecies + which) is not { } ncgr ||
            NdsItemIcons.Block(ncgr, "RAHC") is not { } chr || NdsItemIcons.U32(ncgr, chr + 12) != 3)
        {
            return null; // empty (no female form) or not a 4 bpp character file
        }

        var at = chr + 8 + (int)NdsItemIcons.U32(ncgr, chr + 28);
        if (NdsItemIcons.U32(ncgr, chr + 24) < PixelBytes || at < 0 || at + PixelBytes > ncgr.Length)
        {
            return null;
        }

        return Decrypt(ncgr.AsSpan(at, PixelBytes));
    }

    /// <summary>Undoes the pixel-word XOR stream both ways (key in the first word, run forward; key in the last, run backward) and
    /// keeps the result with more transparent words: the wrong direction gives noise.</summary>
    internal static byte[] Decrypt(ReadOnlySpan<byte> data)
    {
        var forward = data.ToArray();
        var backward = data.ToArray();
        Xor(forward, fromEnd: false);
        Xor(backward, fromEnd: true);
        return Zeros(forward) >= Zeros(backward) ? forward : backward;
    }

    private static void Xor(byte[] data, bool fromEnd)
    {
        var words = data.Length / 2;
        var first = fromEnd ? words - 1 : 0;
        uint seed = NdsItemIcons.U16(data, first * 2);
        for (var n = 0; n < words; n++)
        {
            var i = fromEnd ? words - 1 - n : n;
            var word = (ushort)(NdsItemIcons.U16(data, i * 2) ^ (ushort)seed);
            data[i * 2] = (byte)word;
            data[i * 2 + 1] = (byte)(word >> 8);
            seed = seed * 0x41C64E6D + 0x6073;
        }
    }

    private static int Zeros(byte[] data)
    {
        var count = 0;
        for (var i = 0; i + 1 < data.Length; i += 2)
        {
            if (data[i] == 0 && data[i + 1] == 0)
            {
                count++;
            }
        }

        return count;
    }

    private uint[]? Palette(int species, bool shiny)
    {
        if (NdsItemIcons.NarcFile(_narc, species * FilesPerSpecies + (shiny ? ShinyPalette : NormalPalette)) is not { } nclr ||
            NdsItemIcons.Block(nclr, "TTLP") is not { } ttlp)
        {
            return null;
        }

        var at = ttlp + 8 + (int)NdsItemIcons.U32(nclr, ttlp + 20);
        if (at < 0 || at + 32 > nclr.Length)
        {
            return null;
        }

        var palette = new uint[16];
        for (var i = 0; i < 16; i++)
        {
            var c = NdsItemIcons.U16(nclr, at + i * 2);
            palette[i] = (uint)(((c & 31) * 255 / 31) | (((c >> 5) & 31) * 255 / 31 << 8) | (((c >> 10) & 31) * 255 / 31 << 16));
        }

        return palette;
    }

    /// <summary>The left (first) 80x80 frame of the sheet as RGBA; colour 0 is transparent.</summary>
    private static byte[] Frame(byte[] pixels, uint[] palette)
    {
        var rgba = new byte[FrameSize * FrameSize * 4];
        for (var y = 0; y < FrameSize; y++)
        {
            for (var x = 0; x < FrameSize; x++)
            {
                var b = pixels[(y * SheetWidth + x) / 2];
                var nibble = (x & 1) == 0 ? b & 15 : b >> 4;
                if (nibble == 0)
                {
                    continue;
                }

                var o = (y * FrameSize + x) * 4;
                var rgb = palette[nibble];
                rgba[o] = (byte)rgb;
                rgba[o + 1] = (byte)(rgb >> 8);
                rgba[o + 2] = (byte)(rgb >> 16);
                rgba[o + 3] = 255;
            }
        }

        return rgba;
    }

    /// <summary>Cuts the 80x80 frame to 64x64 round its drawing when the drawing fits (most species), else keeps the whole frame.</summary>
    internal static (byte[] Rgba, int Size) Cut(byte[] rgba)
    {
        int left = FrameSize, top = FrameSize, right = -1, bottom = -1;
        for (var y = 0; y < FrameSize; y++)
        {
            for (var x = 0; x < FrameSize; x++)
            {
                if (rgba[(y * FrameSize + x) * 4 + 3] != 0)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        if (right < 0 || right - left + 1 > SmallSize || bottom - top + 1 > SmallSize)
        {
            return (rgba, FrameSize);
        }

        // centred on the drawing both ways (the bag icon crop does the same)
        var x0 = Math.Clamp((left + right + 1 - SmallSize) / 2, 0, FrameSize - SmallSize);
        var y0 = Math.Clamp((top + bottom + 1 - SmallSize) / 2, 0, FrameSize - SmallSize);
        var cut = new byte[SmallSize * SmallSize * 4];
        for (var y = 0; y < SmallSize; y++)
        {
            Array.Copy(rgba, ((y0 + y) * FrameSize + x0) * 4, cut, y * SmallSize * 4, SmallSize * 4);
        }

        return (cut, SmallSize);
    }
}
