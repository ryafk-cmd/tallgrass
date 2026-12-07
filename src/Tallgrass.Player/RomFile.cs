using System.IO.Compression;
using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player;

/// <summary>Reads a game for a core and loads it the way that core needs (task D1-2): the bytes of a bare ROM
/// file, or of the first playable entry (.gb/.gbc/.gba/.nds) inside a .zip.</summary>
internal static class RomFile
{
    public static byte[]? Read(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return File.ReadAllBytes(path);
        }

        using var zip = ZipFile.OpenRead(path);
        var entry = zip.Entries.FirstOrDefault(e => SystemCores.IsPlayableRomName(e.Name));
        if (entry is null)
        {
            return null;
        }

        ZipLimits.CheckClaimed(entry.Length, ZipLimits.MaxRomBytes, entry.Name);
        using var s = entry.Open();
        using var ms = new MemoryStream();
        ZipLimits.CopyBounded(s, ms, ZipLimits.MaxRomBytes, entry.Name);
        return ms.ToArray();
    }

    /// <summary>Applies the system's core options (call before core.Load) — melonDS's direct boot with FreeBIOS,
    /// touch mode and so on (MelonDsCoreOptions); nothing for mGBA. DS options follow <paramref name="corePath"/> (V200-27: the
    /// legacy melonDS or melonDS DS map).</summary>
    public static void ApplyCoreOptions(LibretroCore core, GameSystem system, string corePath)
    {
        core.MelonDsDs = system == GameSystem.NintendoDS && !SystemCores.IsLegacyDsCore(corePath);
        foreach (var (key, value) in SystemCores.CoreOptions(system, corePath))
        {
            core.Variables[key] = value;
        }

        if (core.MelonDsDs)
        {
            // V200-27c: measuring aid only (TALLGRASS_DS_OPT unset = no change).
            foreach (var (key, value) in MelonDsDsCoreOptions.ParseOverrides(Environment.GetEnvironmentVariable(MelonDsDsCoreOptions.OverrideVariable)))
            {
                core.Variables[key] = value;
            }
        }
    }

    /// <summary>retro_load_game with the game's bytes. melonDS also needs a path (it names its own .sav after the
    /// path's file name and crashes on a null path); mGBA keeps its data-only load so Gen 1-3 stays byte-identical.
    /// Gambatte (the Game Boy Printer session, V18-2) fails a path-less load, so <paramref name="withPath"/> gives it the game's
    /// own file name (the .gb/.gbc inside a zip). The path need not exist: the cores only read the name.</summary>
    public static bool LoadInto(LibretroCore core, GameSystem system, string romPath, byte[] rom, bool withPath = false) =>
        core.LoadGame(system == GameSystem.NintendoDS ? Path.GetFullPath(romPath) : withPath ? InnerName(romPath) : null, rom);

    private static string InnerName(string romPath)
    {
        if (!romPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetFullPath(romPath);
        }

        using var zip = ZipFile.OpenRead(romPath);
        var entry = zip.Entries.FirstOrDefault(e => SystemCores.IsPlayableRomName(e.Name));
        return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(romPath)) ?? "", entry?.Name ?? Path.GetFileName(romPath));
    }
}
