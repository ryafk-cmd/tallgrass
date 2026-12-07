using System.Security.Cryptography;
using System.Text.Json.Serialization;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One Pokemon held in the Vault. The Pokemon itself is the PKHeX file <see cref="FileName"/> beside the index; the
/// rest is copied in at deposit time so the Vault can be listed without opening every file.</summary>
public sealed class VaultEntry
{
    public string Id { get; set; } = "";
    public string FileName { get; set; } = "";
    public int Species { get; set; }
    public string SpeciesName { get; set; } = "";
    public string Nickname { get; set; } = "";
    public int Level { get; set; }
    public string OriginalTrainer { get; set; } = "";
    public int TrainerId { get; set; }
    public List<int> Moves { get; set; } = [];
    public int Generation { get; set; }

    /// <summary>The PKHeX file type ("pk1", "pk2", "pk3" ...); a withdraw needs a save that holds exactly this type.</summary>
    public string Format { get; set; } = "";
    public bool IsShiny { get; set; }

    /// <summary>The library game (file name without extension) the Pokemon was deposited from.</summary>
    public string FromGame { get; set; } = "";
    public string DepositedAt { get; set; } = "";

    /// <summary>PKHeX LegalityAnalysis at deposit time. A flag only: an illegal Pokemon still moves.</summary>
    public bool Legal { get; set; }
    public string LegalityNote { get; set; } = "";

    /// <summary>Task V121-6: the id of the Vault entry this one is an edited copy of; empty for a deposited Pokemon.</summary>
    public string CopiedFrom { get; set; } = "";

    /// <summary>Task V149-3: the player's keep mark (vault-stars). It lives in this index line only, never in the Pokemon file or a save,
    /// so it stays through any re-listing of the index; an edited copy starts unstarred.</summary>
    public bool Starred { get; set; }

    /// <summary>Ordered cross-game and cross-generation journey stops for this Pokemon. Null on legacy Vault entries created before lineage tracking.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<LineageHop>? Journey { get; set; }
}

/// <summary>The Vault's index file: every entry, in deposit order.</summary>
public sealed class VaultIndex
{
    public List<VaultEntry> Entries { get; set; } = [];
}

/// <summary>Task V15-4: the Vault folder under the library root: one PKHeX Pokemon file per Pokemon (the format PKHeX itself
/// opens) plus index.json (VersionedJson). The folder is listed in <see cref="LibraryBackup.TallgrassDataFolders"/>.</summary>
public sealed class VaultStore(string libraryRoot)
{
    public const string FolderName = "vault";

    private const string IndexFileName = "index.json";

    public string FolderPath { get; } = Path.Combine(libraryRoot, FolderName);

    public string IndexPath => Path.Combine(FolderPath, IndexFileName);

    /// <summary>Only the file name is used, so an index.json arriving by sync can never point outside the Vault folder.</summary>
    public string PathFor(VaultEntry entry) => Path.Combine(FolderPath, Path.GetFileName(entry.FileName));

    /// <summary>The index as written. A damaged index is moved aside by ManifestRecovery and read as empty; the Pokemon files
    /// themselves are untouched, and <see cref="VaultService.List"/> lists them again.</summary>
    public VaultIndex ReadIndex(Action<string>? onQuarantined = null) =>
        File.Exists(IndexPath) ? ManifestRecovery.ReadOrQuarantine<VaultIndex?>(IndexPath, null, onQuarantined) ?? new VaultIndex() : new VaultIndex();

    public void SaveIndex(VaultIndex index)
    {
        Directory.CreateDirectory(FolderPath);
        VersionedJson.Write(IndexPath, index);
    }
}

/// <summary>What a deposit or withdraw did. <see cref="Box"/> is -1 for the party; box and slot are where the Pokemon really was
/// (deposit) or really landed (withdraw: Gen 1-2 boxes are lists, so the game keeps them packed).</summary>
public sealed record VaultMoveResult(bool Ok, string Message, VaultEntry? Entry = null, string? Backup = null, int Box = -1, int Slot = -1);

/// <summary>Task V15-4: moves Pokemon between a game's save and the Vault; a withdraw into another generation converts along the
/// games' own transfer paths or is refused with the rule (<see cref="VaultRoutes"/>, V15-5). The Vault keeps the deposited form.
/// Every save write goes through the existing save-safety path first: the save is copied into its save history
/// (<see cref="SaveHistory"/>, the same folder play sessions use) and that copy must exist and match the bytes about to be changed.
/// The new save is written atomically and read back; if it does not hold exactly the expected change the original bytes go back,
/// so a failed move leaves the save byte-identical and the Vault as it was.</summary>
public static partial class VaultService
{
    /// <summary>Pass as the box to deposit from the party.</summary>
    public const int Party = -1;

    /// <summary>Task V147-6: the game a Vault Pokemon came from, as the player knows it. <see cref="VaultEntry.FromGame"/> stores the
    /// library file's stem ("POKEMON_RED"): the matching library entry's title wins, then a catalogue header title, then the stem tidied.</summary>
    public static string FromGameTitle(string fromGame, IEnumerable<LibraryEntry> games)
    {
        if (fromGame.Length == 0)
        {
            return "";
        }

        var library = games.FirstOrDefault(g => string.Equals(Path.GetFileNameWithoutExtension(g.LibraryFileName), fromGame, StringComparison.OrdinalIgnoreCase));
        if (library is not null)
        {
            return library.Title;
        }

        var spaced = fromGame.Replace('_', ' ').Trim();
        var known = Catalogue.Entries.FirstOrDefault(c => c.HeaderTitles.Any(h => string.Equals(h, spaced, StringComparison.OrdinalIgnoreCase)));
        return known?.Title ?? LibraryTitles.ForPatch(fromGame);
    }

    /// <summary>Task V15-6: shown instead of any save write while a game from this install is open (the game would overwrite
    /// the edit, or the edit would corrupt what the game has in memory).</summary>
    public const string GameRunningMessage = "A game is open. Close it first: Tallgrass never changes a save while a game is running.";

    private static readonly EntityImportSettings MoveAsIs = new(EntityImportOption.Disable, EntityImportOption.Enable, EntityImportOption.Disable);

    /// <summary>Copies the Pokemon at <paramref name="box"/>/<paramref name="slot"/> (0-based; box <see cref="Party"/> = the
    /// party) of the game at <paramref name="romPath"/> into the Vault, then removes it from the save once the save's backup
    /// exists. <paramref name="loadSave"/> replaces PKHeX's save detection (unit tests on blank saves).</summary>
    public static VaultMoveResult Deposit(string libraryRoot, string romPath, int box, int slot, DateTimeOffset now,
        Func<byte[], SaveFile?>? loadSave = null, Action<string>? log = null, Func<bool>? gameRunning = null) =>
        DepositCore(libraryRoot, romPath, box, slot, now, loadSave, log, gameRunning, recordVaultStop: true);

    internal static VaultMoveResult DepositCore(string libraryRoot, string romPath, int box, int slot, DateTimeOffset now,
        Func<byte[], SaveFile?>? loadSave, Action<string>? log, Func<bool>? gameRunning, bool recordVaultStop)
    {
        if (GameOpen(gameRunning, romPath))
        {
            return Fail(GameRunningMessage);
        }

        using var gate = LibraryGuard.TryEnter();
        if (gate is null)
        {
            return Fail(LibraryGuard.BusyMessage);
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (Load(savePath, loadSave) is not { } loaded)
        {
            return Fail($"There is no save Tallgrass can read at {savePath}.");
        }

        var (original, sav) = loaded;
        if (box == Party ? slot < 0 || slot >= sav.PartyCount : box < 0 || box >= sav.BoxCount || slot < 0 || slot >= sav.BoxSlotCount)
        {
            return Fail(box == Party ? $"Party slot {slot + 1} is empty." : $"Box {box + 1} slot {slot + 1} does not exist in this save.");
        }

        var pk = box == Party ? sav.GetPartySlotAtIndex(slot) : sav.GetBoxSlotAtIndex(box, slot);
        if (pk.Species == 0)
        {
            return Fail(box == Party ? $"Party slot {slot + 1} is empty." : $"Box {box + 1} slot {slot + 1} is empty.");
        }

        if (box == Party && sav.PartyCount <= 1)
        {
            return Fail("That is the last Pokémon in the party; the game needs at least one.");
        }

        if (box != Party && sav.IsBoxSlotOverwriteProtected(box, slot))
        {
            return Fail($"Box {box + 1} slot {slot + 1} is locked by the game.");
        }

        var fingerprint = Fingerprint(pk);
        var before = Positions(sav, fingerprint).Count;

        // The Pokemon is safe in the Vault before the save is touched.
        var store = new VaultStore(libraryRoot);
        var lineageStore = new LineageStore(libraryRoot);
        var matchKey = PokemonLineage.MatchKey(pk);
        IReadOnlyList<LineageHop> existingJourney = [];
        try
        {
            existingJourney = lineageStore.GetJourney(matchKey, m => log?.Invoke($"lineage: {m}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or NewerSchemaException)
        {
            log?.Invoke($"lineage: could not read prior history ({ex.Message})");
        }

        var sourceGameTitle = PokemonLineage.GameTitleFor(sav, romPath);
        var journey = PokemonLineage.RecordDeposit(existingJourney, pk, sourceGameTitle, sav.Generation, now, recordVaultStop);
        var index = store.ReadIndex(m => log?.Invoke($"vault: {m}"));
        var entry = Describe(pk, romPath, now);
        entry.Id = NewId(index);
        entry.FileName = $"{entry.Id}.{entry.Format}";
        entry.Journey = journey;
        var file = store.PathFor(entry);
        try
        {
            var copy = pk.Clone();
            if (!copy.PartyStatsPresent)
            {
                copy.ResetPartyStats();
            }

            var bytes = new byte[copy.SIZE_PARTY];
            copy.WriteDecryptedDataParty(bytes);
            AtomicFile.WriteAllBytes(file, bytes);
            index.Entries.Add(entry);
            store.SaveIndex(index);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(file);
            return Fail($"The Vault could not be written ({ex.Message}); the save was not changed.");
        }

        if (box == Party)
        {
            sav.DeletePartySlot(slot);
        }
        else
        {
            sav.SetBoxSlotAtIndex(sav.BlankPKM, box, slot, MoveAsIs);

            // A Gen 1 save whose box banks the game never initialised (no box change yet) keeps only the current box, and PKHeX
            // does not write an all-empty box set there: emptying the last box Pokemon would silently not happen (found on real
            // Red/Yellow saves). Marking the boxes initialised makes PKHeX write every box as a proper empty list, the state the
            // game itself reaches on its first box change (and that PKHeX sets when it writes to any other box).
            if (sav is SAV1 { BoxesInitialized: false } gen1)
            {
                gen1.BoxesInitialized = true;
            }
        }

        var write = WriteSave(romPath, savePath, original, sav, loadSave, after => Positions(after, fingerprint).Count == before - 1);
        if (!write.Ok)
        {
            // When the original save could not be put back either, the save's state is unknown: the Vault copy stays (review L1).
            if (!write.Message.Contains("could not be put back", StringComparison.Ordinal))
            {
                RemoveEntry(store, entry.Id);
                TryDelete(file);
            }

            return Fail(write.Message);
        }

        try
        {
            lineageStore.UpsertJourney(matchKey, journey, m => log?.Invoke($"lineage: {m}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or NewerSchemaException)
        {
            log?.Invoke($"lineage: could not save history ({ex.Message})");
        }

        log?.Invoke($"vault: deposited {entry.SpeciesName} Lv{entry.Level} as {entry.Id}; save backup {write.Backup}");
        return new VaultMoveResult(true, $"{entry.SpeciesName} Lv{entry.Level} is in the Vault ({entry.Id}).", entry, write.Backup, box, slot);
    }

    /// <summary>Writes Vault Pokemon <paramref name="entryId"/> into the save of the game at <paramref name="romPath"/>: into
    /// <paramref name="box"/>/<paramref name="slot"/> (0-based) when given, else the first free box slot. Another generation is
    /// converted by <see cref="VaultRoutes.Convert"/> (refused moves leave the save untouched).
    /// The Vault copy is removed only after the save holds it.</summary>
    public static VaultMoveResult Withdraw(string libraryRoot, string entryId, string romPath, int? box = null, int? slot = null,
        Func<byte[], SaveFile?>? loadSave = null, Action<string>? log = null, Func<bool>? gameRunning = null) =>
        WithdrawCore(libraryRoot, entryId, romPath, box, slot, loadSave, log, gameRunning, dryRun: false, DateTimeOffset.UtcNow);

    /// <summary>Task V15-6: everything <see cref="Withdraw"/> checks before it writes (game open, route rules, slot free and not
    /// locked), changing nothing. Returns the plain-English reason a move would be refused, or null when it would go ahead.
    /// The window uses it for inline reasons while a Pokemon is being dragged.</summary>
    public static string? CheckWithdraw(string libraryRoot, string entryId, string romPath, int? box = null, int? slot = null,
        Func<byte[], SaveFile?>? loadSave = null, Func<bool>? gameRunning = null)
    {
        var plan = WithdrawCore(libraryRoot, entryId, romPath, box, slot, loadSave, null, gameRunning, dryRun: true, DateTimeOffset.UtcNow);
        return plan.Ok ? null : plan.Message;
    }

    internal static VaultMoveResult WithdrawCore(string libraryRoot, string entryId, string romPath, int? box, int? slot,
        Func<byte[], SaveFile?>? loadSave, Action<string>? log, Func<bool>? gameRunning, bool dryRun, DateTimeOffset now)
    {
        if (GameOpen(gameRunning, romPath))
        {
            return Fail(GameRunningMessage);
        }

        using var gate = dryRun ? null : LibraryGuard.TryEnter();
        if (!dryRun && gate is null)
        {
            return Fail(LibraryGuard.BusyMessage);
        }

        var store = new VaultStore(libraryRoot);
        var entry = List(libraryRoot, log).FirstOrDefault(e => string.Equals(e.Id, entryId, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            return Fail($"The Vault holds no Pokémon with id {entryId}.");
        }

        PKM? pk;
        try
        {
            var data = File.ReadAllBytes(store.PathFor(entry));
            pk = EntityFormat.GetFromBytes(data, EntityFileExtension.GetContextFromExtension(entry.Format, EntityContext.None));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail($"The Vault file for {entry.Id} could not be read ({ex.Message}).");
        }

        if (pk is null || pk.Species == 0)
        {
            return Fail($"The Vault file for {entry.Id} is not a Pokémon PKHeX can read.");
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (Load(savePath, loadSave) is not { } loaded)
        {
            return Fail($"There is no save Tallgrass can read at {savePath}.");
        }

        var (original, sav) = loaded;

        // Task V15-5: another generation goes through the games' own transfer path (VaultRoutes), or is refused with its rule.
        var conversion = VaultRoutes.Convert(pk, sav);
        if (!conversion.Ok)
        {
            return Fail($"{entry.SpeciesName} cannot move from Gen {entry.Generation} into this Gen {sav.Generation} save. {conversion.Refusal}");
        }

        var crossed = conversion.Pokemon!.GetType() != pk.GetType();
        pk = conversion.Pokemon;

        int targetBox, targetSlot;
        if (box is { } b && slot is { } s)
        {
            if (b < 0 || b >= sav.BoxCount || s < 0 || s >= sav.BoxSlotCount)
            {
                return Fail($"Box {b + 1} slot {s + 1} does not exist in this save.");
            }

            if (sav.GetBoxSlotAtIndex(b, s).Species != 0)
            {
                return Fail($"Box {b + 1} slot {s + 1} already holds a Pokémon.");
            }

            (targetBox, targetSlot) = (b, s);
        }
        else
        {
            var open = sav.NextOpenBoxSlot();
            if (open < 0)
            {
                return Fail("Every box in this save is full.");
            }

            (targetBox, targetSlot) = (open / sav.BoxSlotCount, open % sav.BoxSlotCount);
        }

        if (sav.IsBoxSlotOverwriteProtected(targetBox, targetSlot))
        {
            return Fail($"Box {targetBox + 1} slot {targetSlot + 1} is locked by the game.");
        }

        if (dryRun)
        {
            return new VaultMoveResult(true, "", entry, Box: targetBox, Slot: targetSlot);
        }

        var fingerprint = Fingerprint(pk);
        var before = Positions(sav, fingerprint);
        sav.SetBoxSlotAtIndex(pk, targetBox, targetSlot, MoveAsIs);
        (int Box, int Slot) landed = (targetBox, targetSlot);
        var write = WriteSave(romPath, savePath, original, sav, loadSave, after =>
        {
            var now = Positions(after, fingerprint);
            var added = now.Except(before).ToList();
            if (now.Count != before.Count + 1 || added.Count != 1)
            {
                return false;
            }

            landed = added[0];
            return true;
        });
        if (!write.Ok)
        {
            return Fail(write.Message);
        }

        var removed = "";
        try
        {
            RemoveEntry(store, entry.Id);
            TryDelete(store.PathFor(entry), throwOnError: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            removed = $" (the Vault copy could not be removed: {ex.Message})";
        }

        try
        {
            var lineageStore = new LineageStore(libraryRoot);
            var matchKey = PokemonLineage.MatchKey(pk);
            var prior = entry.Journey is { Count: > 0 }
                ? entry.Journey
                : lineageStore.GetJourney(matchKey, m => log?.Invoke($"lineage: {m}"));
            var destTitle = PokemonLineage.GameTitleFor(sav, romPath);
            var updatedJourney = PokemonLineage.RecordWithdraw(prior, pk, entry.Generation, destTitle, sav.Generation, now);
            entry.Journey = updatedJourney;
            lineageStore.UpsertJourney(matchKey, updatedJourney, m => log?.Invoke($"lineage: {m}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or NewerSchemaException)
        {
            log?.Invoke($"lineage: could not update history ({ex.Message})");
        }

        var route = "";
        if (crossed)
        {
            var (legal, note) = Legality(pk);
            route = $" (moved Gen {entry.Generation} to Gen {sav.Generation} by {conversion.Route} rules; {(legal ? "legal" : "flag: " + note)}"
                + string.Concat(conversion.Notes.Select(n => "; " + n)) + ")";
        }

        log?.Invoke($"vault: withdrew {entry.Id} into box {landed.Box + 1} slot {landed.Slot + 1}{(crossed ? " via " + conversion.Route : "")}; save backup {write.Backup}");
        return new VaultMoveResult(true, $"{entry.SpeciesName} Lv{entry.Level} is in box {landed.Box + 1} slot {landed.Slot + 1}{route}{removed}.", entry, write.Backup, landed.Box, landed.Slot);
    }

    /// <summary>The Vault's Pokemon. Entries whose file is gone are dropped; a Pokemon file with no entry (a damaged index, or a
    /// deposit cut off between its two writes) is listed again, so a Pokemon in the Vault folder is never invisible. With <paramref name="repair"/> false the index is not rewritten (a caller that does not hold the LibraryGuard).</summary>
    public static IReadOnlyList<VaultEntry> List(string libraryRoot, Action<string>? log = null, bool repair = true)
    {
        var store = new VaultStore(libraryRoot);
        if (!Directory.Exists(store.FolderPath))
        {
            return [];
        }

        var index = store.ReadIndex(m => log?.Invoke($"vault: {m}"));
        var kept = index.Entries.Where(e => File.Exists(store.PathFor(e))).ToList();
        var known = kept.Select(e => e.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changed = kept.Count != index.Entries.Count;
        foreach (var file in Directory.EnumerateFiles(store.FolderPath, "*.pk*").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(file);
            if (known.Contains(name) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var ext = Path.GetExtension(name).TrimStart('.');
                if (EntityFormat.GetFromBytes(File.ReadAllBytes(file), EntityFileExtension.GetContextFromExtension(ext, EntityContext.None)) is { Species: > 0 } pk)
                {
                    var entry = Describe(pk, "", new DateTimeOffset(File.GetLastWriteTimeUtc(file), TimeSpan.Zero));
                    entry.Id = Path.GetFileNameWithoutExtension(name);
                    entry.FileName = name;
                    entry.FromGame = "(recovered)";
                    kept.Add(entry);
                    changed = true;
                    log?.Invoke($"vault: listed {name} again (it had no index entry)");
                }
            }
            catch (IOException)
            {
            }
        }

        if (changed && repair)
        {
            try
            {
                store.SaveIndex(new VaultIndex { Entries = kept });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log?.Invoke($"vault: index not rewritten ({ex.Message})");
            }
        }

        return kept;
    }

    /// <summary>Task V149-3: stars or unstars one Vault Pokemon. Only the index line changes (the Pokemon file and every save stay
    /// byte-identical); the list order is untouched, so a star stays through any re-sort.</summary>
    public static VaultMoveResult SetStarred(string libraryRoot, string entryId, bool starred, Action<string>? log = null)
    {
        using var gate = LibraryGuard.TryEnter();
        if (gate is null)
        {
            return Fail(LibraryGuard.BusyMessage);
        }

        var store = new VaultStore(libraryRoot);
        var index = store.ReadIndex(m => log?.Invoke($"vault: {m}"));
        var entry = index.Entries.FirstOrDefault(e => string.Equals(e.Id, entryId, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            return Fail("That Pokémon is no longer in the Vault.");
        }

        if (entry.Starred != starred)
        {
            entry.Starred = starred;
            try
            {
                store.SaveIndex(index);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Fail($"The Vault could not be written ({ex.Message}); nothing was changed.");
            }

            log?.Invoke($"vault: {(starred ? "starred" : "unstarred")} {entry.Id}");
        }

        return new VaultMoveResult(true, $"{entry.SpeciesName} Lv{entry.Level} is {(starred ? "starred" : "no longer starred")}.", entry);
    }

    /// <summary>One line per Vault Pokemon (the --vault-list verb).</summary>
    public static string Line(VaultEntry e) =>
        $"{e.Id} | {e.SpeciesName}{(e.Nickname.Length > 0 && !string.Equals(e.Nickname, e.SpeciesName, StringComparison.OrdinalIgnoreCase) ? $" \"{e.Nickname}\"" : "")} Lv{e.Level}{(e.IsShiny ? " shiny" : "")}"
        + $" | OT {e.OriginalTrainer} {e.TrainerId:00000} | moves {string.Join("/", e.Moves.Where(m => m != 0))} | Gen {e.Generation} {e.Format} | from {e.FromGame}"
        + $" | {(e.Legal ? "legal" : "flag: " + e.LegalityNote)}";

    /// <summary>What identifies one Pokemon across a move (not its slot, not its party stats).</summary>
    internal static string Fingerprint(PKM pk) => string.Join('|', pk.Species, pk.EXP, pk.OriginalTrainerName, pk.TID16, pk.SID16, pk.PID,
        pk.Nickname, string.Join(',', pk.Moves), pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE);

    private static List<(int Box, int Slot)> Positions(SaveFile sav, string fingerprint)
    {
        var found = new List<(int, int)>();
        for (var i = 0; i < sav.PartyCount; i++)
        {
            if (Fingerprint(sav.GetPartySlotAtIndex(i)) == fingerprint)
            {
                found.Add((Party, i));
            }
        }

        for (var b = 0; b < sav.BoxCount; b++)
        {
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                var pk = sav.GetBoxSlotAtIndex(b, s);
                if (pk.Species != 0 && Fingerprint(pk) == fingerprint)
                {
                    found.Add((b, s));
                }
            }
        }

        return found;
    }

    /// <summary>The save-safety path for one save write: back up, write atomically, read back and check. Any failure leaves the
    /// save file with exactly <paramref name="original"/>'s bytes.</summary>
    internal static VaultMoveResult WriteSave(string romPath, string savePath, byte[] original, SaveFile edited,
        Func<byte[], SaveFile?>? loadSave, Func<SaveFile, bool> check)
    {
        string backup;
        try
        {
            var version = new SaveHistory(LibrarySavePaths.HistoryFolder(romPath)).SnapshotSaveEnd(savePath);
            var backupPath = version is null ? null : Path.Combine(LibrarySavePaths.HistoryFolder(romPath), version.FileName);
            if (version is null || !File.Exists(backupPath) || !string.Equals(version.Sha256, Hash(original), StringComparison.OrdinalIgnoreCase))
            {
                return Fail("The save changed while it was being read, or its backup could not be made; nothing was moved.");
            }

            backup = version.FileName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CorruptManifestException or NewerSchemaException)
        {
            return Fail($"The save could not be backed up first ({ex.Message}); nothing was moved.");
        }

        byte[] bytes;
        try
        {
            bytes = edited.Write().ToArray();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException)
        {
            return Fail($"PKHeX could not build the new save ({ex.Message}); the save was not changed.");
        }

        try
        {
            AtomicFile.WriteAllBytes(savePath, bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(savePath + ".tmp");
            return Fail($"The save could not be written ({ex.Message}); it was not changed.");
        }

        var ok = false;
        try
        {
            ok = Load(savePath, loadSave) is { } reread && reread.Bytes.AsSpan().SequenceEqual(bytes) && reread.Save.ChecksumsValid && check(reread.Save);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
        }

        if (ok)
        {
            return new VaultMoveResult(true, "", Backup: backup);
        }

        try
        {
            AtomicFile.WriteAllBytes(savePath, original);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail($"The new save did not read back correctly and the original could not be put back ({ex.Message}); restore {backup} from the save history.");
        }

        return Fail("The new save did not read back correctly; the original save was put back.");
    }

    internal static (byte[] Bytes, SaveFile Save)? Load(string savePath, Func<byte[], SaveFile?>? loadSave)
    {
        if (!File.Exists(savePath))
        {
            return null;
        }

        var bytes = File.ReadAllBytes(savePath);
        var sav = loadSave is not null ? loadSave((byte[])bytes.Clone()) : SaveUtil.TryGetSaveFile((byte[])bytes.Clone(), out var found) ? found : null;
        return sav is null ? null : (bytes, sav);
    }

    internal static VaultEntry Describe(PKM pk, string romPath, DateTimeOffset now)
    {
        var name = PKHeX.Core.SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English);
        var (legal, note) = Legality(pk);
        return new VaultEntry
        {
            Species = pk.Species,
            SpeciesName = name,
            Nickname = pk.IsNicknamed ? pk.Nickname : "",
            Level = pk.CurrentLevel,
            OriginalTrainer = pk.OriginalTrainerName,
            TrainerId = pk.TID16,
            Moves = [.. pk.Moves.Select(m => (int)m)],
            Generation = pk.Format,
            Format = pk.Extension,
            IsShiny = pk.IsShiny,
            FromGame = romPath.Length == 0 ? "" : Path.GetFileNameWithoutExtension(romPath),
            DepositedAt = JournalSession.Format(now),
            Legal = legal,
            LegalityNote = note,
        };
    }

    /// <summary>PKHeX LegalityAnalysis as a flag and a one-line note.</summary>
    private static (bool Legal, string Note) Legality(PKM pk)
    {
        try
        {
            var la = new LegalityAnalysis(pk);
            return la.Valid ? (true, "legal") : (false, FirstProblem(la.Report(false)));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException)
        {
            return (false, "legality could not be checked: " + ex.Message);
        }
    }

    private static string FirstProblem(string report)
    {
        var line = report.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !l.StartsWith("Legal", StringComparison.OrdinalIgnoreCase)) ?? "not legal";
        return line.Length > 160 ? line[..160] : line;
    }

    internal static string NewId(VaultIndex index)
    {
        string id;
        do
        {
            id = Guid.NewGuid().ToString("N")[..8];
        }
        while (index.Entries.Any(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase)));
        return id;
    }

    private static void RemoveEntry(VaultStore store, string id)
    {
        var index = store.ReadIndex();
        if (index.Entries.RemoveAll(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase)) > 0)
        {
            store.SaveIndex(index);
        }
    }

    internal static void TryDelete(string path, bool throwOnError = false)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (!throwOnError && ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    internal static VaultMoveResult Fail(string message) => new(false, message);

    /// <summary>A Player from this install is open, or (review L2) any Player holds one of these games, wherever it runs from.</summary>
    internal static bool GameOpen(Func<bool>? gameRunning, params string[] roms) =>
        (gameRunning ?? PlayerProcessCheck.AnyPlayerRunningFromInstall)() || roms.Any(LibraryGuard.RomOpen);
}
