using System.Buffers.Binary;

namespace Tallgrass.Core;

/// <summary>Task V115-S1: Pokemon pictures read at runtime from the player's own Gen 3 ROM (Ruby, Sapphire, Emerald, FireRed,
/// LeafGreen). Nothing is shipped: the tables are found by scanning the ROM for their shape, so every revision works without a
/// per-game address list. Front pictures are 64x64 4bpp, GBA-BIOS LZ77, with a separate LZ77 palette (normal and shiny); box icons
/// are 32x32 4bpp, two frames, three shared palettes. Pixels are RGBA, index 0 transparent.</summary>
public sealed class Gen3Sprites
{
    public const int FrontSize = 64;
    public const int IconSize = 32;
    public const int ItemIconSize = 24;
    private const int ItemRun = 100;
    private const uint RomBase = 0x08000000;
    private const int InternalSpecies = 412;

    private readonly byte[] _rom;
    private readonly int _frontTable;
    private readonly int _palTable;
    private readonly int _shinyTable;
    private readonly int _iconTable;
    private readonly int _iconPalIndices;
    private readonly int[] _iconPalettes;
    private readonly int _itemTable;

    private Gen3Sprites(byte[] rom, int front, int pal, int shiny, int icon, int iconIdx, int[] iconPals, int itemTable)
    {
        _itemTable = itemTable;
        _rom = rom;
        _frontTable = front;
        _palTable = pal;
        _shinyTable = shiny;
        _iconTable = icon;
        _iconPalIndices = iconIdx;
        _iconPalettes = iconPals;
    }

    public bool HasIcons => _iconTable >= 0 && _iconPalIndices >= 0;

    /// <summary>Scans a Gen 3 ROM; null when the tables are not found (a hack that moved them, or not a Gen 3 game).</summary>
    public static Gen3Sprites? Load(byte[] rom)
    {
        if (rom.Length < 0x100000 || rom.Length > 0x2000000)
        {
            return null;
        }

        var pics = FindSpriteTables(rom, 0);
        var pals = FindSpriteTables(rom, 1);
        var shinies = FindSpriteTables(rom, 2);
        if (pics.Count == 0 || pals.Count == 0 || shinies.Count == 0)
        {
            return null;
        }

        int front = pics[0], pal = pals[0], shiny = shinies[0];

        var (icon, idx, iconPals) = FindIcons(rom);
        return new Gen3Sprites(rom, front, pal, shiny, icon, idx, iconPals, FindItemIcons(rom));
    }

    /// <summary>RGBA of a front picture for a National Dex number, or null when the species has no picture.</summary>
    public byte[]? Front(int nationalSpecies, bool shiny = false)
    {
        var internalId = InternalOf(nationalSpecies);
        if (internalId <= 0)
        {
            return null;
        }

        var ptr = ReadPtr(_frontTable + internalId * 8);
        var pal = ReadPtr((shiny ? _shinyTable : _palTable) + internalId * 8);
        if (ptr < 0 || pal < 0)
        {
            return null;
        }

        var pixels = Lz77(_rom, ptr, 0x4000);
        var colours = Lz77(_rom, pal, 64);
        if (pixels is null || colours is null || pixels.Length < 0x800 || colours.Length < 32)
        {
            return null;
        }

        return ToRgba(pixels, 0, colours, 0, FrontSize, FrontSize);
    }

    /// <summary>RGBA of the first frame of a box icon, or null.</summary>
    public byte[]? Icon(int nationalSpecies)
    {
        if (!HasIcons)
        {
            return null;
        }

        var internalId = InternalOf(nationalSpecies);
        if (internalId <= 0)
        {
            return null;
        }

        var ptr = ReadPtr(_iconTable + internalId * 4);
        var palIndex = _rom[_iconPalIndices + internalId];
        if (ptr < 0 || ptr + 0x400 > _rom.Length || palIndex >= _iconPalettes.Length)
        {
            return null;
        }

        return ToRgba(_rom, ptr, _rom, _iconPalettes[palIndex], IconSize, IconSize);
    }

    /// <summary>V145-1: RGBA of an item's 24x24 bag icon (Gen 3 item id; Poke Balls are 1-12), or null when this game has no item
    /// icons (Ruby, Sapphire) or the entry does not decode.</summary>
    public byte[]? ItemIcon(int itemId)
    {
        if (_itemTable < 0 || itemId < 0)
        {
            return null;
        }

        var ptr = ReadPtr(_itemTable + itemId * 8);
        var pal = ReadPtr(_itemTable + itemId * 8 + 4);
        var pixels = ptr < 0 ? null : Lz77(_rom, ptr, 0x120);
        var colours = pal < 0 ? null : Lz77(_rom, pal, 0x20);
        return pixels is { Length: 0x120 } && colours is { Length: 0x20 } ? ToRgba(pixels, 0, colours, 0, ItemIconSize, ItemIconSize) : null;
    }

    public bool HasItemIcons => _itemTable >= 0;

    /// <summary>The same picture with every opaque pixel set to one colour (dex entries not yet owned).</summary>
    public static byte[] Silhouette(byte[] rgba, byte r, byte g, byte b)
    {
        var copy = (byte[])rgba.Clone();
        for (var i = 0; i < copy.Length; i += 4)
        {
            if (copy[i + 3] != 0)
            {
                copy[i] = r;
                copy[i + 1] = g;
                copy[i + 2] = b;
            }
        }

        return copy;
    }

    /// <summary>RGBA to PNG with alpha (the Core PngWriter is RGB only).</summary>
    public static byte[] ToPng(byte[] rgba, int width, int height)
    {
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr[4..], (uint)height);
        ihdr[8] = 8;
        ihdr[9] = 6; // RGBA
        Chunk(output, "IHDR", ihdr);
        using var raw = new MemoryStream();
        for (var y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            raw.Write(rgba, y * width * 4, width * 4);
        }

        using var compressed = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            raw.Position = 0;
            raw.CopyTo(z);
        }

        Chunk(output, "IDAT", compressed.ToArray());
        Chunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void Chunk(Stream s, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(len, (uint)data.Length);
        s.Write(len);
        var body = new byte[4 + data.Length];
        for (var i = 0; i < 4; i++)
        {
            body[i] = (byte)type[i];
        }

        data.CopyTo(body.AsSpan(4));
        s.Write(body);
        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, RomHashes.Crc32(body));
        s.Write(crc);
    }

    private static int InternalOf(int national) =>
        national is < 1 or > 386 ? -1 : PKHeX.Core.SpeciesConverter.GetInternal3((ushort)national);

    private int ReadPtr(int at)
    {
        if (at < 0 || at + 4 > _rom.Length)
        {
            return -1;
        }

        var v = BinaryPrimitives.ReadUInt32LittleEndian(_rom.AsSpan(at));
        return v >= RomBase && v < RomBase + (uint)_rom.Length ? (int)(v - RomBase) : -1;
    }

    internal static byte[] ToRgba(byte[] pixels, int pixelAt, byte[] colours, int colourAt, int width, int height)
    {
        var palette = new uint[16];
        for (var i = 0; i < 16; i++)
        {
            var c = BinaryPrimitives.ReadUInt16LittleEndian(colours.AsSpan(colourAt + i * 2));
            palette[i] = (uint)(((c & 31) * 255 / 31) | (((c >> 5) & 31) * 255 / 31 << 8) | (((c >> 10) & 31) * 255 / 31 << 16));
        }

        var rgba = new byte[width * height * 4];
        var tilesPerRow = width / 8;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var tile = (y / 8) * tilesPerRow + x / 8;
                var offset = pixelAt + tile * 32 + (y % 8) * 4 + (x % 8) / 2;
                var nibble = (x & 1) == 0 ? pixels[offset] & 15 : pixels[offset] >> 4;
                if (nibble == 0)
                {
                    continue;
                }

                var o = (y * width + x) * 4;
                var rgb = palette[nibble];
                rgba[o] = (byte)rgb;
                rgba[o + 1] = (byte)(rgb >> 8);
                rgba[o + 2] = (byte)(rgb >> 16);
                rgba[o + 3] = 255;
            }
        }

        return rgba;
    }

    /// <summary>GBA BIOS LZ77 (type 0x10). Null when the data is not a valid stream or claims more than <paramref name="max"/> bytes.</summary>
    public static byte[]? Lz77(byte[] rom, int at, int max)
    {
        if (at < 0 || at + 4 > rom.Length || rom[at] != 0x10)
        {
            return null;
        }

        var size = rom[at + 1] | (rom[at + 2] << 8) | (rom[at + 3] << 16);
        if (size <= 0 || size > max)
        {
            return null;
        }

        var output = new byte[size];
        var src = at + 4;
        var dst = 0;
        while (dst < size)
        {
            if (src >= rom.Length)
            {
                return null;
            }

            var flags = rom[src++];
            for (var bit = 0; bit < 8 && dst < size; bit++)
            {
                if ((flags & (0x80 >> bit)) == 0)
                {
                    if (src >= rom.Length)
                    {
                        return null;
                    }

                    output[dst++] = rom[src++];
                    continue;
                }

                if (src + 1 >= rom.Length)
                {
                    return null;
                }

                var length = (rom[src] >> 4) + 3;
                var distance = (((rom[src] & 15) << 8) | rom[src + 1]) + 1;
                src += 2;
                if (distance > dst)
                {
                    return null;
                }

                for (var i = 0; i < length && dst < size; i++)
                {
                    output[dst] = output[dst - distance];
                    dst++;
                }
            }
        }

        return output;
    }

    // gMonFrontPicTable entries are { ptr, u16 size, u16 species }; gMonPaletteTable entries are { ptr, u16 tag, u16 0 } with the
    // tag counting up from 0. A real table is a run of 300+ such entries, which a random byte pattern never makes.
    internal static List<int> FindSpriteTables(byte[] rom, int mode)
    {
        var found = new List<int>();
        for (var at = 0; at + 8 * 300 < rom.Length; at += 4)
        {
            if (LooksLikeSpriteRun(rom, at, mode))
            {
                found.Add(at);
                at += 8 * 300;
            }
        }

        return found;
    }

    private static bool LooksLikeSpriteRun(byte[] rom, int at, int mode)
    {
        for (var i = 0; i < 300; i++)
        {
            var o = at + i * 8;
            var ptr = BinaryPrimitives.ReadUInt32LittleEndian(rom.AsSpan(o));
            if (ptr < RomBase || ptr >= RomBase + (uint)rom.Length)
            {
                return false;
            }

            var a = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(o + 4));
            var b = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(o + 6));
            if (mode == 0 ? a != 0x800 || b != i : a != (mode == 2 ? i + 500 : i) || b != 0)
            {
                return false;
            }
        }

        return true;
    }

    // gMonIconTable: one ROM pointer per species (412 plus the Unown forms, so 412-460) to a 32x64 4bpp sheet (two frames).
    // gMonIconPaletteIndices (one byte each, 0-2) follows it, and the three icon palettes are { ptr, tag 0xDAC0.. } entries right
    // after that, so the palette table is the anchor and the table is found by counting back from it.
    private static (int Icon, int Indices, int[] Palettes) FindIcons(byte[] rom)
    {
        for (var at = 0; at + 24 <= rom.Length; at += 4)
        {
            if (BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(at + 4)) != 0xDAC0 ||
                BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(at + 12)) != 0xDAC1 ||
                BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(at + 20)) != 0xDAC2)
            {
                continue;
            }

            var palettes = new int[3];
            var ok = true;
            for (var i = 0; i < 3 && ok; i++)
            {
                var ptr = BinaryPrimitives.ReadUInt32LittleEndian(rom.AsSpan(at + i * 8));
                ok = ptr >= RomBase && ptr + 32 <= RomBase + (uint)rom.Length;
                palettes[i] = (int)(ptr - RomBase);
            }

            if (!ok)
            {
                continue;
            }

            for (var count = InternalSpecies; count <= 460; count++)
            {
                var indices = at - count;
                var table = indices - count * 4;
                if (table >= 0 && (indices & 3) == 0 && IconTableFits(rom, table, indices, count))
                {
                    return (table, indices, palettes);
                }
            }
        }

        return (-1, -1, []);
    }

    // V145-1: gItemIconTable (Emerald, FireRed, LeafGreen; Ruby and Sapphire have no item icons) is { icon, palette } ROM pointer
    // pairs indexed by item id, the icon a 24x24 4bpp LZ77 picture (0x120 bytes) and the palette a 16-colour LZ77 one (0x20 bytes).
    // A run of 100 such pairs is the table; item 0 is the question mark, so Gen 3 balls 1-12 are their own item ids.
    private static int FindItemIcons(byte[] rom)
    {
        for (var at = 0; at + 8 * ItemRun <= rom.Length; at += 4)
        {
            var i = 0;
            while (i < ItemRun && IsLz(rom, at + i * 8, 0x120) && IsLz(rom, at + i * 8 + 4, 0x20))
            {
                i++;
            }

            if (i == ItemRun)
            {
                return at;
            }
        }

        return -1;
    }

    private static bool IsLz(byte[] rom, int pointerAt, int size)
    {
        var p = BinaryPrimitives.ReadUInt32LittleEndian(rom.AsSpan(pointerAt));
        if (p < RomBase || p - RomBase > (uint)rom.Length - 4)
        {
            return false;
        }

        var o = (int)(p - RomBase);
        return rom[o] == 0x10 && (rom[o + 1] | (rom[o + 2] << 8) | (rom[o + 3] << 16)) == size;
    }

    private static bool IconTableFits(byte[] rom, int table, int indices, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var p = BinaryPrimitives.ReadUInt32LittleEndian(rom.AsSpan(table + i * 4));
            if (p < RomBase || p + 0x400 > RomBase + (uint)rom.Length || rom[indices + i] > 2)
            {
                return false;
            }
        }

        return true;
    }
}
