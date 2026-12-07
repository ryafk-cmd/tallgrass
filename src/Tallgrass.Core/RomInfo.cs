using System.IO.Compression;
using System.Text;

namespace Tallgrass.Core;

/// <summary>Handheld systems Tallgrass supports.</summary>
public enum GameSystem
{
    Unknown = 0,
    GameBoy,
    GameBoyColor,
    GameBoyAdvance,
    NintendoDS,
    Nintendo3DS,
}

/// <summary>Task V1-15 finding 4: the shelf headings read as real product names, not enum names. Library folder
/// names on disk still use the raw enum name (GameSystem.ToString()) - only display text changes here.</summary>
public static class GameSystemDisplay
{
    public static string DisplayName(this GameSystem system) => system switch
    {
        GameSystem.GameBoy => "Game Boy",
        GameSystem.GameBoyColor => "Game Boy Color",
        GameSystem.GameBoyAdvance => "Game Boy Advance",
        GameSystem.NintendoDS => "Nintendo DS",
        GameSystem.Nintendo3DS => "Nintendo 3DS",
        _ => system.ToString(),
    };
}

/// <summary>What a ROM header says about a game dump.</summary>
public sealed record RomInfo(GameSystem System, string Title, string GameCode, string SourceName)
{
    private static readonly string[] RomExtensions = [".gb", ".gbc", ".gba", ".nds", ".3ds", ".cci", ".cia", ".cxi"];

    /// <summary>Identifies a ROM file, or the first ROM inside a .zip. For a 3DS NCSD/NCCH image, also
    /// locates its title via ThreeDsTitle/SmdhInfo (task 1.3's remainder) — a second, deeper read done only
    /// for 3DS files, so every other system's fast 0x200-byte header sniff is unaffected.</summary>
    public static RomInfo Identify(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        RomInfo info;
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.Entries.FirstOrDefault(e => RomExtensions.Contains(Path.GetExtension(e.Name).ToLowerInvariant()));
            if (entry is null)
            {
                return new RomInfo(GameSystem.Unknown, "", "", Path.GetFileName(path));
            }

            using var s = entry.Open();
            info = Identify(ReadHeader(s), entry.Name);
        }
        else
        {
            using var f = File.OpenRead(path);
            info = Identify(ReadHeader(f), Path.GetFileName(path));
        }

        if (info.System != GameSystem.Nintendo3DS)
        {
            return info;
        }

        var title = ThreeDsTitle.Locate(path);
        // The product code "CTR-P-BNDA" ends in the 4-letter game code the catalogue is keyed on.
        var product = ThreeDsCrypto.Inspect(path).ProductCode;
        var code = product.Length >= 4 ? product[^4..] : "";
        return info with { Title = title.Length > 0 ? title : info.Title, GameCode = code };
    }

    /// <summary>SHA-256 of the ROM itself: the file's own bytes, or for a .zip the first ROM inside it (task D1-11). A library
    /// entry's <c>Sha256</c> is of the stored file, which is the zip when a zip was imported, so it can never equal a
    /// <see cref="KnownDumps"/> hash; identity has to be taken from the ROM content. Null if a zip holds no ROM.</summary>
    public static string? ContentSha256(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.Entries.FirstOrDefault(e => RomExtensions.Contains(Path.GetExtension(e.Name).ToLowerInvariant()));
            if (entry is null)
            {
                return null;
            }

            using var s = entry.Open();
            return Convert.ToHexString(global::System.Security.Cryptography.SHA256.HashData(s));
        }

        using var f = File.OpenRead(path);
        return Convert.ToHexString(global::System.Security.Cryptography.SHA256.HashData(f));
    }

    /// <summary>The ROM's bytes and its own file name: the file itself, or the first ROM inside a .zip (task V12-1: patching
    /// works on the base game's real bytes whichever way it was imported). Null if a zip holds no ROM.</summary>
    public static (byte[] Bytes, string Name)? ReadRom(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.Entries.FirstOrDefault(e => RomExtensions.Contains(Path.GetExtension(e.Name).ToLowerInvariant()));
            if (entry is null)
            {
                return null;
            }

            ZipLimits.CheckClaimed(entry.Length, ZipLimits.MaxRomBytes, entry.Name);
            using var s = entry.Open();
            using var ms = new MemoryStream((int)entry.Length);
            ZipLimits.CopyBounded(s, ms, ZipLimits.MaxRomBytes, entry.Name);
            return (ms.ToArray(), entry.Name);
        }

        return (File.ReadAllBytes(path), Path.GetFileName(path));
    }

    /// <summary>Size in bytes of the ROM (inside a zip, its uncompressed size) without reading it. Null if a zip holds no ROM.</summary>
    public static long? RomLength(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return new FileInfo(path).Length;
        }

        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.FirstOrDefault(e => RomExtensions.Contains(Path.GetExtension(e.Name).ToLowerInvariant()))?.Length;
    }

    /// <summary>Identifies a ROM from its first 0x200 bytes (or fewer) and file name.</summary>
    public static RomInfo Identify(ReadOnlySpan<byte> header, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(sourceName);
        var ext = Path.GetExtension(sourceName).ToLowerInvariant();

        // 3DS: NCSD (.3ds/.cci) and NCCH (.cxi) carry a magic at 0x100. CIA has no fixed magic; trust the extension.
        if (header.Length >= 0x104 && (Ascii(header, 0x100, 4) == "NCSD" || Ascii(header, 0x100, 4) == "NCCH"))
        {
            return new RomInfo(GameSystem.Nintendo3DS, "", "", sourceName);
        }

        if (ext == ".cia")
        {
            return new RomInfo(GameSystem.Nintendo3DS, "", "", sourceName);
        }

        // GBA: fixed value 0x96 at 0xB2, title 0xA0 (12), code 0xAC (4).
        if (header.Length >= 0xC0 && header[0xB2] == 0x96 && ext != ".nds")
        {
            return new RomInfo(GameSystem.GameBoyAdvance, Ascii(header, 0xA0, 12), Ascii(header, 0xAC, 4), sourceName);
        }

        // DS: title 0x00 (12), code 0x0C (4), logo CRC 0xCF56 at 0x15C. NdsHeader (task 2.1) parses the
        // rest of the header (maker code, unit code, region, banner offset); RomInfo only needs Title/Code.
        if (header.Length >= 0x160 && header[0x15C] == 0x56 && header[0x15D] == 0xCF)
        {
            var nds = NdsHeaderInfo.Parse(header);
            return new RomInfo(GameSystem.NintendoDS, nds.Title, nds.GameCode, sourceName);
        }

        // GB/GBC: Nintendo logo starts CE ED 66 66 at 0x104; CGB flag at 0x143.
        if (header.Length >= 0x150 && header[0x104] == 0xCE && header[0x105] == 0xED && header[0x106] == 0x66 && header[0x107] == 0x66)
        {
            var cgb = header[0x143];
            var isColor = cgb is 0x80 or 0xC0;
            var titleLength = cgb is 0x80 or 0xC0 ? 11 : 16;
            return new RomInfo(isColor ? GameSystem.GameBoyColor : GameSystem.GameBoy, Ascii(header, 0x134, titleLength), "", sourceName);
        }

        return new RomInfo(GameSystem.Unknown, "", "", sourceName);
    }

    private static byte[] ReadHeader(Stream s)
    {
        var buf = new byte[0x200];
        var n = s.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
        return buf[..n];
    }

    private static string Ascii(ReadOnlySpan<byte> b, int offset, int length)
    {
        var slice = b.Slice(offset, length);
        var end = slice.IndexOf((byte)0);
        if (end >= 0)
        {
            slice = slice[..end];
        }

        return Encoding.ASCII.GetString(slice).Trim();
    }
}
