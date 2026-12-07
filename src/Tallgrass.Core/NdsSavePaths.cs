namespace Tallgrass.Core;

/// <summary>Where melonDS itself will read/write a DS game's battery save (task 2.7) — unlike mGBA, melonDS
/// never exposes RETRO_MEMORY_SAVE_RAM; it manages its own save file directly (NDSCart_SRAMManager),
/// deriving the filename from the ROM's own path. Confirmed live from the real melonDS libretro source
/// (github.com/libretro/melonDS, src/libretro/libretro.cpp): `path_basename(info-&gt;path)` then
/// `path_remove_extension`, plus a ".sav" suffix, inside whatever directory GET_SAVE_DIRECTORY pointed to.
/// <para>This also means melonDS requires a real file path for the ROM (info-&gt;path), not just in-memory
/// data — passing data-only (Tallgrass's usual pattern for a ROM extracted from a zip, e.g.
/// Program.cs's ExtractFirstGbRom) derives no usable basename. Whoever wires DS loading into the Player
/// must always pass a real path alongside the data.</para></summary>
public static class NdsSavePaths
{
    /// <summary>The filename melonDS will use for this ROM's save, e.g. "Pokemon Diamond.nds" -&gt;
    /// "Pokemon Diamond.sav" — extension-stripped basename plus ".sav", matching melonDS's own
    /// path_basename + path_remove_extension exactly.</summary>
    public static string ExpectedFileName(string romPath) =>
        Path.GetFileNameWithoutExtension(romPath) + ".sav";

    /// <summary>The full path melonDS will read/write within a given save directory.</summary>
    public static string ExpectedPath(string saveDirectory, string romPath) =>
        Path.Combine(saveDirectory, ExpectedFileName(romPath));
}
