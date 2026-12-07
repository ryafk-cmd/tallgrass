namespace Tallgrass.Core;

/// <summary>Where a game's battery save (task 1.4), save-state slots (task 1.5) and save history (task 1.11)
/// live, relative to its entry in the managed library: alongside the ROM file, same name, different
/// extension/folder. The (libraryRoot, entry) overloads just combine to the ROM's own full path, so a
/// process that already has that path (e.g. Tallgrass.Player, invoked with it directly) can call the
/// path-only overloads instead without needing the library root or the LibraryEntry at all.</summary>
public static class LibrarySavePaths
{
    /// <summary>The .sav path for a library entry's battery save, next to its ROM file.</summary>
    public static string BatterySavePath(string libraryRoot, LibraryEntry entry) =>
        BatterySavePath(Path.Combine(libraryRoot, entry.LibraryFileName));

    /// <summary>The .sav path for a game's battery save, next to its ROM file at <paramref name="romPath"/>.</summary>
    public static string BatterySavePath(string romPath) => Path.ChangeExtension(romPath, ".sav");

    /// <summary>Task V19-6: the file whose hash a resume state is recorded against: the .sav, or a 3DS game's save pack.</summary>
    public static string ResumeSavePath(string romPath, GameSystem system) =>
        system == GameSystem.Nintendo3DS ? ThreeDsSaveSync.PackPath(romPath) : BatterySavePath(romPath);

    /// <summary>The .rtc path for a library entry's GBC MBC3 real-time-clock state (task 1.4-RTC), next to
    /// its ROM file — separate from .sav so PKHeX.Core's save-type detection never sees extra trailing
    /// bytes it doesn't expect.</summary>
    public static string RtcStatePath(string libraryRoot, LibraryEntry entry) =>
        RtcStatePath(Path.Combine(libraryRoot, entry.LibraryFileName));

    /// <summary>The .rtc path for a game's RTC state, next to its ROM file at <paramref name="romPath"/>.</summary>
    public static string RtcStatePath(string romPath) => Path.ChangeExtension(romPath, ".rtc");

    /// <summary>The save-state slot folder for a library entry, next to its ROM file.</summary>
    public static string SaveStateFolder(string libraryRoot, LibraryEntry entry) =>
        SaveStateFolder(Path.Combine(libraryRoot, entry.LibraryFileName));

    /// <summary>The save-state slot folder for a game's ROM file at <paramref name="romPath"/>.</summary>
    public static string SaveStateFolder(string romPath) =>
        Path.Combine(Path.GetDirectoryName(romPath) ?? "", Path.GetFileNameWithoutExtension(romPath) + ".states");

    /// <summary>Task V17-8 (L3): the save-state folder the Player really uses. With the Game Boy Printer on, Game Boy and Game Boy Color
    /// games run on gambatte and keep their states in a "-gambatte" folder of their own; every reader of states goes through this.</summary>
    public static string StatesFolderFor(string romPath, GameSystem system, bool printerOn) =>
        SaveStateFolder(romPath) + (UsesPrinterStates(system, printerOn) ? PrinterStatesSuffix : "");

    /// <summary>The suffix of the gambatte (printer session) save-state folder.</summary>
    public const string PrinterStatesSuffix = "-gambatte";

    /// <summary>True when the game's states live in the gambatte folder: the printer is on and the game is a Game Boy or Game Boy Color one.</summary>
    public static bool UsesPrinterStates(GameSystem system, bool printerOn) =>
        printerOn && system is GameSystem.GameBoy or GameSystem.GameBoyColor;

    /// <summary>The save-history folder (task 1.11) for a library entry, next to its ROM file.</summary>
    public static string HistoryFolder(string libraryRoot, LibraryEntry entry) =>
        HistoryFolder(Path.Combine(libraryRoot, entry.LibraryFileName));

    /// <summary>The save-history folder for a game's ROM file at <paramref name="romPath"/>.</summary>
    public static string HistoryFolder(string romPath) =>
        Path.Combine(Path.GetDirectoryName(romPath) ?? "", Path.GetFileNameWithoutExtension(romPath) + ".history");
}
