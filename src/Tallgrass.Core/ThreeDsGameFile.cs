using System.IO.Compression;

namespace Tallgrass.Core;

/// <summary>Task V13-2: the Azahar core only loads a game from a real file on disk (need_fullpath), never from bytes.
/// A bare .3ds/.cci/.cxi is used where it is; a .zip's game entry (a 3DS dump is ~2-4 GB) is extracted once into the
/// game's own cache folder and reused while the zip is unchanged.</summary>
public static class ThreeDsGameFile
{
    /// <summary>True for a 3DS game file name the core loads (.3ds / .cci / .cxi).</summary>
    public static bool IsGameName(string name) =>
        name.EndsWith(".3ds", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith(".cci", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith(".cxi", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the zip holds a game the core can load (not, say, only a .cia). False for an unreadable zip.</summary>
    public static bool ZipHoldsGame(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            return zip.Entries.Any(e => IsGameName(e.Name));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The game file to hand the core, or null when romPath holds no 3DS game. extracted is true when this
    /// call had to unpack it (slow: gigabytes), false when the file was used in place or the cached copy still matched.</summary>
    public static string? Resolve(string romPath, string cacheDir, out bool extracted)
    {
        extracted = false;
        if (!File.Exists(romPath))
        {
            return null;
        }

        if (!romPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return IsGameName(romPath) ? Path.GetFullPath(romPath) : null;
        }

        using var zip = ZipFile.OpenRead(romPath);
        var entry = zip.Entries.FirstOrDefault(e => IsGameName(e.Name));
        if (entry is null)
        {
            return null;
        }

        Directory.CreateDirectory(cacheDir);
        var target = Path.Combine(cacheDir, entry.Name);
        var stampPath = target + ".source";
        var zipInfo = new FileInfo(romPath);
        var stamp = $"{zipInfo.FullName}|{zipInfo.Length}|{zipInfo.LastWriteTimeUtc.Ticks}|{entry.Length}|{entry.Crc32:X8}";
        if (File.Exists(target) && new FileInfo(target).Length == entry.Length && File.Exists(stampPath) && File.ReadAllText(stampPath) == stamp)
        {
            return target;
        }

        // Unpack beside the target and move it in, so an extraction cut off half way never passes for the game.
        var part = target + ".part";
        entry.ExtractToFile(part, overwrite: true);
        File.Move(part, target, overwrite: true);
        File.WriteAllText(stampPath, stamp);
        extracted = true;
        return target;
    }
}
