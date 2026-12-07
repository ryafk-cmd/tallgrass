using System.Buffers.Binary;

namespace Tallgrass.Core;

/// <summary>V145-1b: the bag icons of a Gen 4 DS game (Diamond, Pearl, Platinum, HeartGold, SoulSilver) read from the player's own
/// ROM. The item icons are NCGR/NCLR pairs in one NARC (itemtool/itemdata/item_icon.narc in DP and Pt, a/0/1/8 in HGSS); the ARM9
/// binary (BLZ-compressed in Pt and HGSS) holds the item table { data, icon, palette, Gen 3 id } that names each item's pair. The
/// table is found by its shape (items 1-12, the Gen 3 balls, have data = Gen 3 id = item id), not by a per-game offset. V146-1c: a
/// Gen 5 game (Black, White, Black 2, White 2) keeps the pairs in a/0/2/5 and a plain { icon, palette } table in the ARM9, found by
/// its own shape (entry 0 is the first pair, and the 92 TMs share one icon). <see cref="Load"/> returns null for anything it cannot read.</summary>
public sealed class NdsItemIcons
{
    /// <summary>Icons are cropped to the 24 px slot of the Gen 3 bag icons, centred on the drawing (a DS icon is a 32 px cell with
    /// the item in its top-left 24 px).</summary>
    public const int IconSize = 24;

    /// <summary>Dream Ball's item id in Gen 5 (PKHeX ball 25).</summary>
    public const int DreamBallItem = 576;

    private static readonly string[] IconArchives = ["itemtool/itemdata/item_icon.narc", "a/0/1/8"];

    private const string Gen5IconArchive = "a/0/2/5";

    /// <summary>TM01 to TM92 in Gen 5: one disc icon, a palette per type.</summary>
    private const int Gen5FirstTm = 328, Gen5LastTm = 419;

    /// <summary>Black 2 and White 2 end at Reveal Glass (638); Black's table stops after item 626.</summary>
    private const int Gen5MaxItems = 639;

    private readonly byte[] _narc;
    private readonly byte[] _table;
    private readonly int _count;
    private readonly int _stride;
    private readonly int _iconAt;

    private NdsItemIcons(byte[] narc, byte[] table, int count, int stride, int iconAt)
    {
        _narc = narc;
        _table = table;
        _count = count;
        _stride = stride;
        _iconAt = iconAt;
    }

    /// <summary>Items this game's table has (465 in Diamond and Pearl, 468 in Platinum, 537 in HeartGold and SoulSilver, 627 in Black,
    /// 639 in White 2).</summary>
    public int ItemCount => _count;

    public static NdsItemIcons? Load(byte[] rom)
    {
        ArgumentNullException.ThrowIfNull(rom);
        try
        {
            if (Arm9(rom) is not { } arm9)
            {
                return null;
            }

            // HeartGold has an a/0/2/5 too, so the Gen 4 table is tried first; Gen 5 games have no such table
            if (LoadGen4(rom, arm9) is { } gen4)
            {
                return gen4;
            }

            return FileByPath(rom, Gen5IconArchive) is { } gen5 && NarcCount(gen5) is var gen5Files && gen5Files > 0
                ? LoadGen5(gen5, gen5Files, arm9)
                : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidDataException)
        {
            // a damaged or unexpected ROM: no icons
        }

        return null;
    }

    private static NdsItemIcons? LoadGen4(byte[] rom, byte[] arm9)
    {
        if (IconArchives.Select(p => FileByPath(rom, p)).FirstOrDefault(n => n is not null) is not { } narc ||
            NarcCount(narc) is var files && files <= 0)
        {
            return null;
        }

        var at = FindTable(arm9, files);
        if (at is null && Unpack(arm9) is { } unpacked)
        {
            arm9 = unpacked;
            at = FindTable(arm9, files);
        }

        if (at is not { } start)
        {
            return null;
        }

        var count = TableLength(arm9, start, files);
        return new NdsItemIcons(narc, arm9[start..(start + count * 8)], count, 8, 2);
    }

    /// <summary>The item's 24x24 icon as RGBA, or null for an item this game does not have (or that shows the "?" icon).</summary>
    public byte[]? Icon(int itemId)
    {
        if (itemId < 1 || itemId >= _count)
        {
            return null;
        }

        var icon = U16(_table, itemId * _stride + _iconAt);
        var palette = U16(_table, itemId * _stride + _iconAt + 2);
        if (icon == U16(_table, _iconAt) || NarcFile(_narc, icon) is not { } ncgr || NarcFile(_narc, palette) is not { } nclr)
        {
            return null; // entry 0 is the placeholder "?" icon
        }

        if (Block(ncgr, "RAHC") is not { } chr || Block(nclr, "TTLP") is not { } ttlp || U32(ncgr, chr + 12) != 3)
        {
            return null; // not a 4 bpp character block
        }

        var pixelAt = chr + 8 + (int)U32(ncgr, chr + 28);
        var colourAt = ttlp + 8 + (int)U32(nclr, ttlp + 20);
        if (pixelAt + 32 * 32 / 2 > ncgr.Length || colourAt + 32 > nclr.Length)
        {
            return null;
        }

        return Crop(Gen3Sprites.ToRgba(ncgr, pixelAt, nclr, colourAt, 32, 32));
    }

    /// <summary>PKHeX ball id to the DS item id: 1-16 (Master to Cherish) are the same, 17-24 are the Apricorn balls of HeartGold
    /// and SoulSilver (Fast 492 to Sport 499), 25 is Gen 5's Dream Ball (576). Null for Beast and later balls (not in a DS game).</summary>
    public static int? BallItem(int ball) => ball switch
    {
        >= 1 and <= 16 => ball,
        >= 17 and <= 24 => ball + 475,
        25 => DreamBallItem,
        _ => null,
    };

    /// <summary>Gen 5: the ARM9 (BLZ-packed in Black and White) holds stride-4 { icon, palette } entries.</summary>
    private static NdsItemIcons? LoadGen5(byte[] narc, int files, byte[] arm9)
    {
        var at = FindGen5Table(arm9, files);
        if (at is null && Unpack(arm9) is { } unpacked)
        {
            arm9 = unpacked;
            at = FindGen5Table(arm9, files);
        }

        if (at is not { } start)
        {
            return null;
        }

        var count = 1;
        while (count < Gen5MaxItems && start + (count + 1) * 4 <= arm9.Length &&
               U16(arm9, start + count * 4) is var icon && icon >= 2 && icon < files &&
               U16(arm9, start + count * 4 + 2) is var pal && pal >= 2 && pal < files)
        {
            count++;
        }

        return count > Gen5LastTm ? new NdsItemIcons(narc, arm9[start..(start + count * 4)], count, 4, 0) : null;
    }

    /// <summary>The Gen 5 table: entry 0 is the "?" placeholder, Master Ball (entry 1) is the NARC's first pair (2, 3), entries 1-12
    /// (the Gen 3 balls) lie inside the NARC, and TM01 to TM92 all name one icon (other lists holding (2, 3) do not).</summary>
    private static int? FindGen5Table(byte[] arm9, int files)
    {
        for (var at = 0; at + (Gen5LastTm + 1) * 4 <= arm9.Length; at += 2)
        {
            if (U16(arm9, at + 4) != 2 || U16(arm9, at + 6) != 3)
            {
                continue;
            }

            var match = U16(arm9, at) is var unknown && unknown >= 2 && unknown < files;
            for (var i = 1; i <= 12 && match; i++)
            {
                match = U16(arm9, at + i * 4) is var icon && icon >= 2 && icon < files && U16(arm9, at + i * 4 + 2) < files;
            }

            var tm = U16(arm9, at + Gen5FirstTm * 4);
            for (var i = Gen5FirstTm + 1; i <= Gen5LastTm && match; i++)
            {
                match = U16(arm9, at + i * 4) == tm;
            }

            if (match)
            {
                return at;
            }
        }

        return null;
    }

    private static byte[] Crop(byte[] rgba)
    {
        int left = 32, top = 32, right = -1, bottom = -1;
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                if (rgba[(y * 32 + x) * 4 + 3] != 0)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        var x0 = right < 0 ? 0 : Math.Clamp((left + right + 1 - IconSize) / 2, 0, 32 - IconSize);
        var y0 = bottom < 0 ? 0 : Math.Clamp((top + bottom + 1 - IconSize) / 2, 0, 32 - IconSize);
        var cropped = new byte[IconSize * IconSize * 4];
        for (var y = 0; y < IconSize; y++)
        {
            Array.Copy(rgba, ((y0 + y) * 32 + x0) * 4, cropped, y * IconSize * 4, IconSize * 4);
        }

        return cropped;
    }

    /// <summary>The item table: stride 8, entry i of 1-12 is { i, icon, palette, i } with both indices inside the icon NARC.</summary>
    private static int? FindTable(byte[] arm9, int files)
    {
        for (var at = 0; at + 13 * 8 <= arm9.Length; at += 2)
        {
            var match = true;
            for (var i = 1; i <= 12 && match; i++)
            {
                var e = at + i * 8;
                match = U16(arm9, e) == i && U16(arm9, e + 6) == i && U16(arm9, e + 2) < files && U16(arm9, e + 4) < files;
            }

            if (match)
            {
                return at;
            }
        }

        return null;
    }

    /// <summary>Entries run until one is not an item (data id past its own index, an index outside the NARC, a Gen 3 id past 376).</summary>
    private static int TableLength(byte[] arm9, int at, int files)
    {
        var i = 1;
        for (; at + (i + 1) * 8 <= arm9.Length; i++)
        {
            var e = at + i * 8;
            if (U16(arm9, e) > i || U16(arm9, e + 2) is var icon && (icon < 2 || icon >= files) ||
                U16(arm9, e + 4) is var pal && (pal < 2 || pal >= files) || U16(arm9, e + 6) > 376)
            {
                break;
            }
        }

        return i;
    }

    private static byte[]? Arm9(byte[] rom)
    {
        var offset = (int)U32(rom, 0x20);
        var size = (int)U32(rom, 0x2C);
        return offset > 0 && size > 0 && (long)offset + size <= rom.Length ? rom[offset..(offset + size)] : null;
    }

    /// <summary>Undoes the DS SDK's backward LZ ("BLZ") on an ARM9 binary: its last 8 bytes give the packed length, the footer
    /// length and how many bytes it grows by; the packed run is read and written from the end towards the start.</summary>
    internal static byte[]? Unpack(byte[] data)
    {
        if (data.Length < 8)
        {
            return null;
        }

        var lengths = U32(data, data.Length - 8);
        var grow = (int)U32(data, data.Length - 4);
        var footer = (int)(lengths >> 24);
        var packed = (int)(lengths & 0xFFFFFF);
        if (footer is < 8 or > 11 || packed <= footer || packed > data.Length || grow is <= 0 or > 0x400000)
        {
            return null;
        }

        var output = new byte[data.Length + grow];
        Array.Copy(data, output, data.Length);
        var start = data.Length - packed;
        var src = data.Length - footer;
        var dst = output.Length;
        while (dst > start && src > start)
        {
            int flags = data[--src];
            for (var bit = 0; bit < 8 && dst > start; bit++, flags <<= 1)
            {
                if ((flags & 0x80) == 0)
                {
                    output[--dst] = data[--src];
                    continue;
                }

                var pair = data[--src] << 8;
                pair |= data[--src];
                var length = (pair >> 12) + 3;
                var back = (pair & 0xFFF) + 3;
                for (; length > 0 && dst > start; length--)
                {
                    dst--;
                    output[dst] = output[dst + back];
                }
            }
        }

        return dst == start ? output : null;
    }

    /// <summary>A file of the ROM's NitroFS by its path, walking the file name table from the root directory.</summary>
    internal static byte[]? FileByPath(byte[] rom, string path)
    {
        var fnt = (int)U32(rom, 0x40);
        var fat = (int)U32(rom, 0x48);
        var dir = 0;
        var parts = path.Split('/');
        for (var p = 0; p < parts.Length; p++)
        {
            var entry = fnt + dir * 8;
            var at = fnt + (int)U32(rom, entry);
            var fileId = U16(rom, entry + 4);
            var next = -1;
            for (int kind; (kind = rom[at++]) != 0;)
            {
                var name = System.Text.Encoding.ASCII.GetString(rom, at, kind & 0x7F);
                at += kind & 0x7F;
                var isDir = (kind & 0x80) != 0;
                var match = name == parts[p] && isDir == (p < parts.Length - 1);
                if (isDir)
                {
                    if (match)
                    {
                        next = U16(rom, at) & 0xFFF;
                        break;
                    }

                    at += 2;
                }
                else if (match)
                {
                    var start = (int)U32(rom, fat + fileId * 8);
                    var end = (int)U32(rom, fat + fileId * 8 + 4);
                    return start > 0 && end > start && end <= rom.Length ? rom[start..end] : null;
                }
                else
                {
                    fileId++;
                }
            }

            if (next < 0)
            {
                return null;
            }

            dir = next;
        }

        return null;
    }

    internal static int NarcCount(byte[] narc) =>
        narc.Length > 0x1C && narc.AsSpan(0, 4).SequenceEqual("NARC"u8) && narc.AsSpan(0x10, 4).SequenceEqual("BTAF"u8)
            ? (int)U32(narc, 0x18)
            : -1;

    internal static byte[]? NarcFile(byte[] narc, int index)
    {
        const int btaf = 0x10;
        if (index < 0 || index >= NarcCount(narc))
        {
            return null;
        }

        var btnf = btaf + (int)U32(narc, btaf + 4);
        var gmif = btnf + (int)U32(narc, btnf + 4);
        var start = gmif + 8 + (int)U32(narc, btaf + 12 + index * 8);
        var end = gmif + 8 + (int)U32(narc, btaf + 16 + index * 8);
        return start >= gmif && end > start && end <= narc.Length ? narc[start..end] : null;
    }

    /// <summary>The offset of a Nitro file's first block (RAHC in an NCGR, TTLP in an NCLR) when it has that tag.</summary>
    internal static int? Block(byte[] file, string tag)
    {
        if (file.Length < 0x20)
        {
            return null;
        }

        int at = U16(file, 0x0C);
        return at + 0x20 <= file.Length && System.Text.Encoding.ASCII.GetString(file, at, 4) == tag ? at : null;
    }

    internal static ushort U16(byte[] b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at));

    internal static uint U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at));
}
