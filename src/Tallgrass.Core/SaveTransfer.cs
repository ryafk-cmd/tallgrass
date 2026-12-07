using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Why an import was refused, or Ok.</summary>
public enum SaveImportProblem
{
    None,
    NotFound,
    Empty,
    WrongSize,
    NotARecognisedSave,
    WrongGame,
    WrongSystem,
}

/// <summary>The verdict on a file offered for import. <see cref="Message"/> is one plain sentence for the status line.</summary>
public sealed record SaveImportCheck(SaveImportProblem Problem, string Message, bool ChecksumsBroken = false)
{
    public bool Ok => Problem == SaveImportProblem.None;
}

/// <summary>What an import did: the verdict, and the history copy of the save it replaced (null when the game had no save yet).</summary>
public sealed record SaveImportResult(SaveImportCheck Check, SaveVersion? BackedUp, bool Written);

/// <summary>Task V119-4: copy a game's battery save out to a file and bring one back in. An import never overwrites the live
/// save without a copy of it in the game's save history first (the same history a session end and a restore use); a file that
/// PKHeX or the size check refuses is never written. The Vault is untouched: this only moves the .sav next to the ROM.</summary>
public static class SaveTransfer
{
    /// <summary>The name offered in the save dialog: "Title save.sav".</summary>
    public static string SuggestedExportName(LibraryEntry entry)
    {
        var clean = string.Concat(entry.Title.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim();
        return (clean.Length == 0 ? "game" : clean) + " save.sav";
    }

    /// <summary>Copies the live save to <paramref name="destination"/>; a missing save throws FileNotFoundException. Returns the byte count.</summary>
    public static long Export(string liveSavePath, string destination)
    {
        if (!File.Exists(liveSavePath))
        {
            throw new FileNotFoundException("This game has no save yet.", liveSavePath);
        }

        if (string.Equals(Path.GetFullPath(liveSavePath), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("That is the game's own save file; pick another place.");
        }

        var bytes = File.ReadAllBytes(liveSavePath);
        AtomicFile.WriteAllBytes(destination, bytes);
        return bytes.Length;
    }

    /// <summary>Checks a file against the game it would go to. With a live save: same size, and (when PKHeX reads both) the same
    /// kind of save. Without one: PKHeX must recognise the file, and when <paramref name="system"/> is known it must be a save of that
    /// handheld (a Gen 4 save does not go into a GBA game). <paramref name="loadSave"/> is the PKHeX test seam.</summary>
    public static SaveImportCheck Check(string liveSavePath, string importPath, Func<byte[], SaveFile?>? loadSave = null, GameSystem system = GameSystem.Unknown)
    {
        if (!File.Exists(importPath))
        {
            return new(SaveImportProblem.NotFound, "That file is not there any more.");
        }

        return CheckBytes(liveSavePath, File.ReadAllBytes(importPath), loadSave, system);
    }

    private static SaveImportCheck CheckBytes(string liveSavePath, byte[] incoming, Func<byte[], SaveFile?>? loadSave, GameSystem system)
    {
        if (incoming.Length == 0)
        {
            return new(SaveImportProblem.Empty, "That file is empty, so nothing was imported.");
        }

        var newSav = Load(incoming, loadSave);
        var live = File.Exists(liveSavePath) ? File.ReadAllBytes(liveSavePath) : null;
        if (live is not null && live.Length != incoming.Length)
        {
            return new(SaveImportProblem.WrongSize, $"That file is {incoming.Length:N0} bytes but this game's save is {live.Length:N0}, so it is not a save for this game.");
        }

        if (newSav is null)
        {
            return new(SaveImportProblem.NotARecognisedSave, "That file is not a Pokémon save PKHeX recognises, so nothing was imported.");
        }

        if (live is not null && Load(live, loadSave) is { } liveSav && liveSav.GetType() != newSav.GetType())
        {
            return new(SaveImportProblem.WrongGame, $"That is a {newSav.Version} save and this game's save is {liveSav.Version}, so nothing was imported.");
        }

        if (live is null && system != GameSystem.Unknown && !SaveIsFor(newSav, system))
        {
            return new(SaveImportProblem.WrongSystem, $"That is a {newSav.Version} save, which does not belong on {system.DisplayName()}, so nothing was imported.");
        }

        return new(SaveImportProblem.None, "Looks like a save for this game.", !newSav.ChecksumsValid);
    }

    /// <summary>Checks, then backs up the live save into <paramref name="history"/>, then writes the file over it atomically.
    /// The write never happens without a verified backup of an existing save. Nothing is written when the check fails.</summary>
    public static SaveImportResult Import(string liveSavePath, SaveHistory history, string importPath, Func<byte[], SaveFile?>? loadSave = null, GameSystem system = GameSystem.Unknown)
    {
        if (!File.Exists(importPath))
        {
            return new(new(SaveImportProblem.NotFound, "That file is not there any more."), null, false);
        }

        var incoming = File.ReadAllBytes(importPath);
        var check = CheckBytes(liveSavePath, incoming, loadSave, system);
        if (!check.Ok)
        {
            return new(check, null, false);
        }

        SaveVersion? backup = null;
        if (File.Exists(liveSavePath))
        {
            backup = history.SnapshotSaveEnd(liveSavePath)
                ?? throw new IOException("The current save could not be backed up, so nothing was imported.");
            if (!File.Exists(Path.Combine(history.HistoryFolder, backup.FileName)))
            {
                throw new IOException("The backup of the current save is missing, so nothing was imported.");
            }
        }

        var dir = Path.GetDirectoryName(liveSavePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        AtomicFile.WriteAllBytes(liveSavePath, incoming);
        return new(check, backup, true);
    }

    /// <summary>True when the save's generation is one this handheld plays (Gen 1-2 Game Boy, 3 GBA, 4-5 DS, 6-7 3DS).</summary>
    private static bool SaveIsFor(SaveFile sav, GameSystem system) => system switch
    {
        GameSystem.GameBoy or GameSystem.GameBoyColor => sav.Generation is 1 or 2,
        GameSystem.GameBoyAdvance => sav.Generation == 3,
        GameSystem.NintendoDS => sav.Generation is 4 or 5,
        GameSystem.Nintendo3DS => sav.Generation is 6 or 7,
        _ => true,
    };

    private static SaveFile? Load(byte[] bytes, Func<byte[], SaveFile?>? loadSave)
    {
        try
        {
            var copy = (byte[])bytes.Clone();
            return loadSave is not null ? loadSave(copy) : SaveUtil.TryGetSaveFile(copy, out var found) ? found : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidOperationException)
        {
            return null;
        }
    }
}
