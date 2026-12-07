using System.Security.Cryptography;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Result of moving a fainted Nuzlocke Pokémon into a Graveyard PC box (<see cref="NuzlockeGraveyard.MoveToGraveyardBox"/>).
/// <see cref="FromBox"/> is -1 when the Pokémon was moved from the party; otherwise 0-based box index.</summary>
public sealed record GraveyardMoveResult(
    bool Moved,
    string Message,
    string? BackupPath = null,
    int FromBox = -1,
    int FromSlot = -1,
    int ToBox = -1,
    int ToSlot = -1);

/// <summary>
/// Souldew B8: opt-in Graveyard PC box for Nuzlocke runs. Moves a fainted/caught Pokémon from the party or another PC box
/// into a designated Graveyard box (defaulting to the last box) in a Gen 1–5 save file.
/// Enforces <see cref="TestGamesGuard"/>, creates a SHA-256 verified <see cref="SaveHistory"/> backup under
/// <c>libraryRoot</c> before touching the save, writes atomically via <see cref="AtomicFile"/>, and verifies the written
/// save by reading it back (restoring the original bytes on any failure).
/// </summary>
public static class NuzlockeGraveyard
{
    public const string BackupFolderName = "graveyard-backups";

    public const string TestGamesMessage = "This save is in a test-games folder, which Tallgrass never writes to; the save was not changed.";

    private static readonly EntityImportSettings MoveAsIs = new(EntityImportOption.Disable, EntityImportOption.Disable, EntityImportOption.Disable);

    /// <summary>Lists the box names of a Gen 1–5 save file for UI selection, or an empty list if unreadable/unsupported.</summary>
    public static IReadOnlyList<string> GetBoxNames(string savePath, Func<byte[], SaveFile?>? loadSave = null)
    {
        if (string.IsNullOrWhiteSpace(savePath) || !File.Exists(savePath))
        {
            return [];
        }

        try
        {
            var bytes = File.ReadAllBytes(savePath);
            var sav = LoadSave(bytes, loadSave);
            if (sav is null || sav.Generation is < 1 or > 5 || !sav.HasBox || sav.BoxCount <= 0)
            {
                return [];
            }

            return [.. Enumerable.Range(0, sav.BoxCount).Select(i => BoxName(sav, i))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            return [];
        }
    }

    /// <summary>
    /// Moves a Pokémon matching <paramref name="species"/> (and optional <paramref name="nickname"/>) from the party or a PC box
    /// into an empty slot of <paramref name="targetBoxIndex"/> (0-based; null defaults to the last box).
    /// Refuses paths under <c>test-games/</c>, refuses moving the last party member, refuses full boxes, and backs up the save first.
    /// </summary>
    public static GraveyardMoveResult MoveToGraveyardBox(
        string libraryRoot,
        string savePath,
        int species,
        string? nickname = null,
        int? targetBoxIndex = null,
        Func<byte[], SaveFile?>? loadSave = null,
        Func<bool>? gameRunning = null)
    {
        if (string.IsNullOrWhiteSpace(libraryRoot) || string.IsNullOrWhiteSpace(savePath))
        {
            return Refuse("A library folder and save path are required; nothing was changed.");
        }

        if (species <= 0)
        {
            return Refuse("No Pokémon species was specified; nothing was changed.");
        }

        if (TestGamesGuard.IsUnderTestGames(savePath) || TestGamesGuard.IsUnderTestGames(libraryRoot))
        {
            return Refuse(TestGamesMessage);
        }

        using var gate = LibraryGuard.TryEnter();
        if (gate is null)
        {
            return Refuse(LibraryGuard.BusyMessage);
        }

        if (gameRunning?.Invoke() == true)
        {
            return Refuse(VaultService.GameRunningMessage);
        }

        if (!File.Exists(savePath))
        {
            return Refuse("No save file was found at that path; nothing was changed.");
        }

        byte[] original;
        try
        {
            original = File.ReadAllBytes(savePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Refuse($"The save file could not be read ({ex.Message}); nothing was changed.");
        }

        var sav = LoadSave(original, loadSave);
        if (sav is null)
        {
            return Refuse("Tallgrass could not read this save file; nothing was changed.");
        }

        if (sav.Generation is < 1 or > 5)
        {
            return Refuse($"Graveyard box supports Gen 1 to 5 saves. This is a Gen {sav.Generation} save, so it was not changed.");
        }

        if (!sav.HasBox || sav.BoxCount <= 0)
        {
            return Refuse("This save has no PC boxes; nothing was changed.");
        }

        var destBox = targetBoxIndex ?? (sav.BoxCount - 1);
        if (destBox < 0 || destBox >= sav.BoxCount)
        {
            return Refuse($"This save has boxes 1 to {sav.BoxCount}; box {destBox + 1} does not exist.");
        }

        var (fromBox, fromSlot, foundPk, alreadyInDest) = LocatePokemon(sav, species, nickname, destBox);
        if (foundPk is null)
        {
            return alreadyInDest
                ? Refuse($"That Pokémon is already in {BoxName(sav, destBox)}; nothing was changed.")
                : Refuse("Could not find a matching Pokémon in the party or PC boxes; nothing was changed.");
        }

        if (fromBox < 0 && sav.PartyCount <= 1)
        {
            return Refuse("Cannot move your last party Pokémon to the Graveyard box; catch or withdraw another Pokémon first.");
        }

        var destSlot = FindEmptySlot(sav, destBox);
        if (destSlot < 0)
        {
            return Refuse($"{BoxName(sav, destBox)} is full; choose another Graveyard box or free a slot first.");
        }

        string backupPath;
        try
        {
            var historyFolder = Path.Combine(libraryRoot, BackupFolderName, SafeStem(savePath));
            var history = new SaveHistory(historyFolder);
            var version = history.SnapshotSaveEnd(savePath);
            var candidate = version is null ? null : Path.Combine(historyFolder, version.FileName);
            if (version is null || candidate is null || !File.Exists(candidate)
                || !string.Equals(version.Sha256, Hash(original), StringComparison.OrdinalIgnoreCase))
            {
                return Refuse("The save changed while it was being read, or its backup could not be verified; nothing was moved.");
            }

            backupPath = candidate;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or NewerSchemaException)
        {
            return Refuse($"The save could not be backed up first ({ex.Message}); nothing was moved.");
        }

        var beforeInDest = CountMatchingInBox(sav, destBox, species, nickname);
        var beforePartyCount = sav.PartyCount;
        var displayName = !string.IsNullOrWhiteSpace(foundPk.Nickname)
            ? foundPk.Nickname.Trim()
            : PKHeX.Core.SpeciesName.GetSpeciesName(foundPk.Species, (int)LanguageID.English);
        var boxLabel = BoxName(sav, destBox);

        var copy = foundPk.Clone();
        sav.SetBoxSlotAtIndex(copy, destBox, destSlot, MoveAsIs);
        if (fromBox < 0)
        {
            sav.DeletePartySlot(fromSlot);
        }
        else
        {
            sav.SetBoxSlotAtIndex(sav.BlankPKM, fromBox, fromSlot, MoveAsIs);
        }

        if (sav is SAV1 { BoxesInitialized: false } gen1)
        {
            gen1.BoxesInitialized = true;
        }

        byte[] written;
        try
        {
            written = sav.Write().ToArray();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException)
        {
            return Refuse($"PKHeX could not build the updated save ({ex.Message}); the save was not changed.", backupPath);
        }

        try
        {
            AtomicFile.WriteAllBytes(savePath, written);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Refuse($"The save could not be written ({ex.Message}); it was not changed.", backupPath);
        }

        var landedSlot = destSlot;
        var verified = false;
        try
        {
            var rereadBytes = File.ReadAllBytes(savePath);
            var reread = LoadSave(rereadBytes, loadSave);
            if (reread is not null
                && rereadBytes.AsSpan().SequenceEqual(written)
                && reread.ChecksumsValid
                && CountMatchingInBox(reread, destBox, species, nickname) == beforeInDest + 1
                && (fromBox >= 0 || reread.PartyCount == beforePartyCount - 1))
            {
                landedSlot = FindMatchingSlotInBox(reread, destBox, species, nickname, destSlot);
                verified = true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
        }

        if (verified)
        {
            return new GraveyardMoveResult(true, $"Moved {displayName} to {boxLabel}.", backupPath, fromBox, fromSlot, destBox, landedSlot);
        }

        try
        {
            AtomicFile.WriteAllBytes(savePath, original);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Refuse($"The updated save did not read back cleanly and the original could not be restored ({ex.Message}); restore from {backupPath}.", backupPath);
        }

        return Refuse("The updated save did not read back cleanly; the original save was restored.", backupPath);
    }

    private static GraveyardMoveResult Refuse(string message, string? backupPath = null) =>
        new(false, message, BackupPath: backupPath);

    private static SaveFile? LoadSave(byte[] bytes, Func<byte[], SaveFile?>? loadSave) =>
        loadSave is not null
            ? loadSave((byte[])bytes.Clone())
            : SaveUtil.TryGetSaveFile((byte[])bytes.Clone(), out var found) ? found : null;

    private static (int FromBox, int FromSlot, PKM? Pk, bool AlreadyInDest) LocatePokemon(SaveFile sav, int species, string? nickname, int destBox)
    {
        // Party first: prefer a fainted member (0 HP) if multiple of the same species exist in the party.
        var partyCount = sav.PartyCount;
        var fallbackPartySlot = -1;
        PKM? fallbackPartyPk = null;
        for (var i = 0; i < partyCount; i++)
        {
            var pk = sav.GetPartySlotAtIndex(i);
            if (!Matches(pk, species, nickname))
            {
                continue;
            }

            if (pk.Stat_HPCurrent == 0)
            {
                return (-1, i, pk, false);
            }

            if (fallbackPartySlot < 0)
            {
                fallbackPartySlot = i;
                fallbackPartyPk = pk;
            }
        }

        if (fallbackPartyPk is not null)
        {
            return (-1, fallbackPartySlot, fallbackPartyPk, false);
        }

        // PC boxes (excluding the destination graveyard box).
        for (var b = 0; b < sav.BoxCount; b++)
        {
            if (b == destBox)
            {
                continue;
            }

            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                if (sav.IsBoxSlotOverwriteProtected(b, s))
                {
                    continue;
                }

                var pk = sav.GetBoxSlotAtIndex(b, s);
                if (Matches(pk, species, nickname))
                {
                    return (b, s, pk, false);
                }
            }
        }

        var inDest = CountMatchingInBox(sav, destBox, species, nickname) > 0;
        return (-1, -1, null, inDest);
    }

    private static bool Matches(PKM pk, int species, string? nickname) =>
        pk.Species == species
        && !pk.IsEgg
        && (string.IsNullOrWhiteSpace(nickname) || string.Equals(pk.Nickname.Trim(), nickname.Trim(), StringComparison.OrdinalIgnoreCase));

    private static int FindEmptySlot(SaveFile sav, int box)
    {
        for (var s = 0; s < sav.BoxSlotCount; s++)
        {
            if (!sav.IsBoxSlotOverwriteProtected(box, s) && sav.GetBoxSlotAtIndex(box, s).Species == 0)
            {
                return s;
            }
        }

        return -1;
    }

    private static int CountMatchingInBox(SaveFile sav, int box, int species, string? nickname)
    {
        var count = 0;
        for (var s = 0; s < sav.BoxSlotCount; s++)
        {
            if (Matches(sav.GetBoxSlotAtIndex(box, s), species, nickname))
            {
                count++;
            }
        }

        return count;
    }

    private static int FindMatchingSlotInBox(SaveFile sav, int box, int species, string? nickname, int preferred)
    {
        if (preferred >= 0 && preferred < sav.BoxSlotCount && Matches(sav.GetBoxSlotAtIndex(box, preferred), species, nickname))
        {
            return preferred;
        }

        for (var s = sav.BoxSlotCount - 1; s >= 0; s--)
        {
            if (Matches(sav.GetBoxSlotAtIndex(box, s), species, nickname))
            {
                return s;
            }
        }

        return preferred;
    }

    private static string BoxName(SaveFile sav, int box)
    {
        var name = sav is IBoxDetailName named ? named.GetBoxName(box) : "";
        return string.IsNullOrWhiteSpace(name) ? $"Box {box + 1}" : name.Trim();
    }

    private static string SafeStem(string savePath)
    {
        var stem = Path.GetFileNameWithoutExtension(savePath);
        var safe = new string([.. stem.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        return safe.Length == 0 ? "save" : safe;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
