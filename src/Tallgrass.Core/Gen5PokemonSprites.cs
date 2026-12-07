using System.Buffers.Binary;

namespace Tallgrass.Core;

/// <summary>Wave 3 (Souldew B9 / look rule 11): the Gen 5 battle front pictures of a Black, White, Black 2 or White 2 ROM,
/// read from the player's own dump. The pictures live in one NARC (<c>a/0/0/4</c>), twenty files per National Dex number:
/// static front male (+0), static front female (+1), animated front sheets/cells (+2..+8), back sprites (+9..+17), normal
/// palette (+18) and shiny palette (+19). Each static front is an LZ11-packed (or LZ10/uncompressed) 4 bpp NCGR of 96x96
/// pixels arranged as four NDS 1D OAM hardware blocks of 8x8 tiles (64x64 top-left, 32x64 top-right, 64x32 bottom-left,
/// 32x32 bottom-right). <see cref="Load"/> returns null for anything else (including Gen 4 <c>a/0/0/4</c>).</summary>
public sealed class Gen5PokemonSprites
{
    /// <summary>One static Gen 5 battle picture.</summary>
    public const int FrameSize = 96;

    /// <summary>The Gen 4 DS front size: a Gen 5 picture whose drawing fits in 80x80 (but not 64x64) is cut to 80x80.</summary>
    public const int MediumSize = NdsPokemonSprites.FrameSize;

    /// <summary>The Gen 3 front size: a Gen 5 picture whose drawing fits in 64x64 is cut to 64x64.</summary>
    public const int SmallSize = NdsPokemonSprites.SmallSize;

    /// <summary>Genesect: the last species in Gen 5.</summary>
    public const int LastSpecies = 649;

    private const string ArchivePath = "a/0/0/4";
    private const int FilesPerSpecies = 20, FrontMale = 0, FrontFemale = 1, NormalPalette = 18, ShinyPalette = 19;
    private const int PixelBytes = FrameSize * FrameSize / 2;
    private const int MaxDecompressedSize = 0x100000;

    // 96x96 = 12x12 tiles laid out in 4 NDS OAM blocks: (tileX, tileY, tilesW, tilesH)
    private static readonly (int X, int Y, int W, int H)[] OamBlocks =
    [
        (0, 0, 8, 8),
        (8, 0, 4, 8),
        (0, 8, 8, 4),
        (8, 8, 4, 4),
    ];

    private readonly byte[] _narc;

    private Gen5PokemonSprites(byte[] narc) => _narc = narc;

    public static Gen5PokemonSprites? Load(byte[] rom)
    {
        ArgumentNullException.ThrowIfNull(rom);
        try
        {
            if (rom.Length < 0x200)
            {
                return null;
            }

            if (NdsItemIcons.FileByPath(rom, ArchivePath) is { } narc &&
                NdsItemIcons.NarcCount(narc) >= (LastSpecies + 1) * FilesPerSpecies)
            {
                var found = new Gen5PokemonSprites(narc);
                if (found.Front(1) is not null)
                {
                    return found; // Bulbasaur's static front and palette read: Gen 5 archive verified
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidDataException)
        {
            // a damaged or unexpected ROM: no pictures
        }

        return null;
    }

    /// <summary>The species' front picture as RGBA with its side (64 when the drawing fits in 64x64, 80 when it fits in 80x80,
    /// else 96), or null when the species is out of range or its files do not read.</summary>
    public (byte[] Rgba, int Size)? Front(int nationalSpecies, bool shiny = false)
    {
        if (nationalSpecies is < 1 or > LastSpecies)
        {
            return null;
        }

        try
        {
            var pixels = Pixels(nationalSpecies, FrontMale) ?? Pixels(nationalSpecies, FrontFemale);
            if (pixels is null || Palette(nationalSpecies, shiny) is not { } palette)
            {
                return null;
            }

            return Cut(DecodeFrame(pixels, palette));
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private byte[]? Pixels(int species, int which)
    {
        if (NdsItemIcons.NarcFile(_narc, species * FilesPerSpecies + which) is not { } raw)
        {
            return null;
        }

        var ncgr = UnpackIfNeeded(raw);
        if (ncgr is null || !ncgr.AsSpan(0, Math.Min(4, ncgr.Length)).SequenceEqual("RGCN"u8) ||
            NdsItemIcons.Block(ncgr, "RAHC") is not { } chr || NdsItemIcons.U32(ncgr, chr + 12) != 3)
        {
            return null;
        }

        var at = chr + 8 + (int)NdsItemIcons.U32(ncgr, chr + 28);
        if (NdsItemIcons.U32(ncgr, chr + 24) < PixelBytes || at < 0 || at + PixelBytes > ncgr.Length)
        {
            return null;
        }

        return ncgr[at..(at + PixelBytes)];
    }

    private uint[]? Palette(int species, bool shiny)
    {
        if (NdsItemIcons.NarcFile(_narc, species * FilesPerSpecies + (shiny ? ShinyPalette : NormalPalette)) is not { } raw)
        {
            return null;
        }

        var nclr = UnpackIfNeeded(raw);
        if (nclr is null || NdsItemIcons.Block(nclr, "TTLP") is not { } ttlp)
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

    private static byte[]? UnpackIfNeeded(byte[] raw)
    {
        if (raw.Length < 4)
        {
            return null;
        }

        if (raw[0] is 0x10 or 0x11)
        {
            return DecompressLz(raw);
        }

        return raw;
    }

    /// <summary>Decompresses Nintendo DS LZ10 (0x10) or LZ11 (0x11) streams with full bounds validation; returns null on
    /// malformed or truncated input.</summary>
    internal static byte[]? DecompressLz(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
        {
            return null;
        }

        return data[0] switch
        {
            0x10 => DecompressLz10(data),
            0x11 => DecompressLz11(data),
            _ => null,
        };
    }

    private static byte[]? DecompressLz10(ReadOnlySpan<byte> data)
    {
        var size = data[1] | (data[2] << 8) | (data[3] << 16);
        if (size is <= 0 or > MaxDecompressedSize)
        {
            return null;
        }

        var output = new byte[size];
        var src = 4;
        var dst = 0;
        while (dst < size)
        {
            if (src >= data.Length)
            {
                return null;
            }

            int flags = data[src++];
            for (var bit = 0; bit < 8 && dst < size; bit++)
            {
                if ((flags & (0x80 >> bit)) == 0)
                {
                    if (src >= data.Length)
                    {
                        return null;
                    }

                    output[dst++] = data[src++];
                    continue;
                }

                if (src + 2 > data.Length)
                {
                    return null;
                }

                int b1 = data[src++];
                int b2 = data[src++];
                var length = (b1 >> 4) + 3;
                var disp = (((b1 & 0xF) << 8) | b2) + 1;
                if (disp > dst)
                {
                    return null;
                }

                for (var k = 0; k < length && dst < size; k++)
                {
                    output[dst] = output[dst - disp];
                    dst++;
                }
            }
        }

        return output;
    }

    private static byte[]? DecompressLz11(ReadOnlySpan<byte> data)
    {
        var size = data[1] | (data[2] << 8) | (data[3] << 16);
        var src = 4;
        if (size == 0)
        {
            if (data.Length < 8)
            {
                return null;
            }

            var ext = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4, 4));
            if (ext is 0 or > MaxDecompressedSize)
            {
                return null;
            }

            size = (int)ext;
            src = 8;
        }
        else if (size > MaxDecompressedSize)
        {
            return null;
        }

        var output = new byte[size];
        var dst = 0;
        while (dst < size)
        {
            if (src >= data.Length)
            {
                return null;
            }

            int flags = data[src++];
            for (var bit = 0; bit < 8 && dst < size; bit++)
            {
                if ((flags & (0x80 >> bit)) == 0)
                {
                    if (src >= data.Length)
                    {
                        return null;
                    }

                    output[dst++] = data[src++];
                    continue;
                }

                if (src >= data.Length)
                {
                    return null;
                }

                int b1 = data[src++];
                var indicator = b1 >> 4;
                int length;
                int disp;
                if (indicator == 0)
                {
                    if (src + 2 > data.Length)
                    {
                        return null;
                    }

                    int b2 = data[src++];
                    int b3 = data[src++];
                    length = (((b1 & 0xF) << 4) | (b2 >> 4)) + 0x11;
                    disp = (((b2 & 0xF) << 8) | b3) + 1;
                }
                else if (indicator == 1)
                {
                    if (src + 3 > data.Length)
                    {
                        return null;
                    }

                    int b2 = data[src++];
                    int b3 = data[src++];
                    int b4 = data[src++];
                    length = (((b1 & 0xF) << 12) | (b2 << 4) | (b3 >> 4)) + 0x111;
                    disp = (((b3 & 0xF) << 8) | b4) + 1;
                }
                else
                {
                    if (src + 1 > data.Length)
                    {
                        return null;
                    }

                    int b2 = data[src++];
                    length = indicator + 1;
                    disp = (((b1 & 0xF) << 8) | b2) + 1;
                }

                if (disp > dst)
                {
                    return null;
                }

                for (var k = 0; k < length && dst < size; k++)
                {
                    output[dst] = output[dst - disp];
                    dst++;
                }
            }
        }

        return output;
    }

    /// <summary>Decodes the 4-block 1D OAM 96x96 4 bpp character data into RGBA; colour 0 is transparent.</summary>
    internal static byte[] DecodeFrame(ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> palette)
    {
        var rgba = new byte[FrameSize * FrameSize * 4];
        var tileIndex = 0;
        foreach (var (bx, by, bw, bh) in OamBlocks)
        {
            for (var ty = 0; ty < bh; ty++)
            {
                for (var tx = 0; tx < bw; tx++)
                {
                    var tileOffset = tileIndex++ * 32;
                    var destX0 = (bx + tx) * 8;
                    var destY0 = (by + ty) * 8;
                    for (var py = 0; py < 8; py++)
                    {
                        var rowOffset = tileOffset + py * 4;
                        var destRow = (destY0 + py) * FrameSize + destX0;
                        for (var px = 0; px < 8; px++)
                        {
                            var b = pixels[rowOffset + (px >> 1)];
                            var nibble = (px & 1) == 0 ? b & 15 : b >> 4;
                            if (nibble == 0)
                            {
                                continue;
                            }

                            var o = (destRow + px) * 4;
                            var rgb = palette[nibble];
                            rgba[o] = (byte)rgb;
                            rgba[o + 1] = (byte)(rgb >> 8);
                            rgba[o + 2] = (byte)(rgb >> 16);
                            rgba[o + 3] = 255;
                        }
                    }
                }
            }
        }

        return rgba;
    }

    /// <summary>Cuts the 96x96 frame to 64x64 or 80x80 centred on its drawing when it fits, else keeps the full 96x96 frame.</summary>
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

        if (right < 0)
        {
            return (rgba, FrameSize);
        }

        var w = right - left + 1;
        var h = bottom - top + 1;
        var side = w <= SmallSize && h <= SmallSize
            ? SmallSize
            : w <= MediumSize && h <= MediumSize
                ? MediumSize
                : FrameSize;

        if (side == FrameSize)
        {
            return (rgba, FrameSize);
        }

        var x0 = Math.Clamp((left + right + 1 - side) / 2, 0, FrameSize - side);
        var y0 = Math.Clamp((top + bottom + 1 - side) / 2, 0, FrameSize - side);
        var cut = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
        {
            Array.Copy(rgba, ((y0 + y) * FrameSize + x0) * 4, cut, y * side * 4, side * 4);
        }

        return (cut, side);
    }
}
