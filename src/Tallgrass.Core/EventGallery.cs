using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V111-7: one officially distributed Mystery Gift card PKHeX.Core ships (no download). <see cref="Key"/> is
/// "G&lt;generation&gt;:&lt;index&gt;" into the shipped list for that generation.</summary>
public sealed record EventCard(string Key, int Generation, string Title, int CardId, int Species, int Level, string Trainer, bool Shiny, string Format)
{
    public string SpeciesName => Species > 0 ? SpeciesName_(Species) : "Item or other gift";

    /// <summary>"Karrablast Lv50 - It's a Karrablast! (#2, OT SMR2011, PGF)".</summary>
    public string Text => $"{SpeciesName}{(Shiny ? " (shiny)" : "")}{(Level > 0 ? $" Lv{Level}" : "")} - {(Title.Length > 0 ? Title : "untitled")} (#{CardId}"
        + (Trainer.Length > 0 ? $", OT {Trainer}" : "") + $", {Format})";

    private static string SpeciesName_(int species) => PKHeX.Core.SpeciesName.GetSpeciesName((ushort)species, (int)LanguageID.English);
}

/// <summary>Task V111-7: the official event gallery. Lists the Mystery Gift events PKHeX.Core ships per generation and adds one to
/// a save's own gift slots through the Vault's save-safety path (backup to the save history first, atomic write, read back,
/// original put back on any failure). Only Gen 4-7 saves have gift slots; never toward Home. Gen 1-3 ship no cards.</summary>
public static class EventGallery
{
    public const int FirstGeneration = 1;

    public const int LastGeneration = 9;

    private static readonly object Gate = new();

    private static IReadOnlyList<MysteryGift>? all;

    private static IReadOnlyList<MysteryGift> All()
    {
        lock (Gate)
        {
            return all ??= [.. EncounterEvent.GetAllEvents(sorted: false)];
        }
    }

    private static List<MysteryGift> OfGeneration(int generation) => [.. All().Where(g => g.Generation == generation)];

    /// <summary>Why a generation has no list or no add, in one line; null when cards are shipped and a save can take them.</summary>
    public static string? Note(int generation) => generation switch
    {
        >= 1 and <= 3 => "PKHeX ships no event cards for Generation " + generation + ".",
        >= 8 and <= 9 => "Tallgrass lists these cards but cannot add them: Gen " + generation + " saves are not supported for gifts.",
        < 1 or > 9 => "There is no Generation " + generation + ".",
        _ => null,
    };

    /// <summary>Every shipped card of one generation (empty for Gen 1-3), in PKHeX's order.</summary>
    public static IReadOnlyList<EventCard> List(int generation) =>
        [.. OfGeneration(generation).Select((g, i) => Describe(g, generation, i))];

    private static EventCard Describe(MysteryGift g, int generation, int index) =>
        new($"G{generation}:{index}", generation, g.CardTitle ?? "", g.CardID, g.Species, g.IsEgg ? 1 : g.Level, g.OriginalTrainerName ?? "", g.IsShiny, g.GetType().Name);

    private static MysteryGift? Find(string key, out string? error)
    {
        error = null;
        var parts = key.Split(':');
        if (parts.Length != 2 || !parts[0].StartsWith('G') || !int.TryParse(parts[0][1..], out var generation) || !int.TryParse(parts[1], out var index))
        {
            error = $"\"{key}\" is not an event card key.";
            return null;
        }

        var cards = OfGeneration(generation);
        if (index < 0 || index >= cards.Count)
        {
            error = $"There is no event card {key}.";
            return null;
        }

        return cards[index];
    }

    /// <summary>Everything <see cref="Add"/> checks before it writes, changing nothing: the plain-English reason a card would be
    /// refused, or null when it would go ahead.</summary>
    public static string? Check(string cardKey, string romPath, Func<byte[], SaveFile?>? loadSave = null, Func<bool>? gameRunning = null)
    {
        var plan = Plan(cardKey, romPath, loadSave, gameRunning, out _, out _, out _, out _);
        return plan.Ok ? null : plan.Message;
    }

    private static VaultMoveResult Plan(string cardKey, string romPath, Func<byte[], SaveFile?>? loadSave, Func<bool>? gameRunning,
        out MysteryGift? gift, out (byte[] Bytes, SaveFile Save) loaded, out IMysteryGiftStorageProvider? provider, out int slot)
    {
        gift = null;
        loaded = default;
        provider = null;
        slot = -1;
        if (VaultService.GameOpen(gameRunning, romPath))
        {
            return VaultService.Fail(VaultService.GameRunningMessage);
        }

        gift = Find(cardKey, out var error);
        if (gift is null)
        {
            return VaultService.Fail(error!);
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (VaultService.Load(savePath, loadSave) is not { } found)
        {
            return VaultService.Fail($"There is no save Tallgrass can read at {savePath}.");
        }

        loaded = found;
        var sav = found.Save;
        if (sav is not IMysteryGiftStorageProvider p || sav is SAV7b)
        {
            return VaultService.Fail($"A Gen {sav.Generation} save of this game has no Mystery Gift slots, so the card cannot be added.");
        }

        if (gift is not DataMysteryGift data)
        {
            return VaultService.Fail("This card is not a kind a save can hold.");
        }

        // A save whose game PKHeX cannot name (a blank one) is checked by generation only.
        var named = sav.Version is not (GameVersion.Invalid or GameVersion.Any);
        if (gift.Generation != sav.Generation || (named && !Receivable(gift.Version, sav.Version)))
        {
            return VaultService.Fail($"This card (Gen {gift.Generation}) cannot be received by {sav.Version} (a Gen {sav.Generation} save).");
        }

        if (sav is SAV4 sav4 && !sav4.IsMysteryGiftUnlocked)
        {
            return VaultService.Fail("This Gen 4 save has not unlocked Mystery Gift yet: finish the game's unlock first.");
        }

        // Slots are typed (a Gen 4 save has 8 PGT slots for received gifts and 3 PCD wondercard slots): only a slot of the card's
        // own kind can hold it.
        var storage = p.MysteryGiftStorage;
        var ofKind = false;
        for (var i = 0; i < storage.GiftCountMax; i++)
        {
            var existing = storage.GetMysteryGift(i);
            if (existing.GetType() != data.GetType())
            {
                continue;
            }

            ofKind = true;
            if (existing.IsEmpty)
            {
                provider = p;
                slot = i;
                return new VaultMoveResult(true, "", Box: i);
            }
        }

        return VaultService.Fail(ofKind
            ? "Every Mystery Gift slot in this save that can hold this card is full."
            : $"This save has no Mystery Gift slot for a {data.GetType().Name} card.");
    }

    /// <summary>Whether a card marked for <paramref name="card"/> reaches a save of <paramref name="save"/>. PKHeX groups Gen 4 cards
    /// under D (Diamond/Pearl/Platinum) and HG (HeartGold/SoulSilver); Gen 5-7 use groups GameVersion.Contains understands.</summary>
    private static bool Receivable(GameVersion card, GameVersion save) => card.Contains(save) || card switch
    {
        GameVersion.D => save is GameVersion.D or GameVersion.P or GameVersion.Pt,
        GameVersion.HG => save is GameVersion.HG or GameVersion.SS,
        _ => false,
    };

    /// <summary>Puts the card into the first free gift slot of the game's save. The save is backed up first and read back; it
    /// is left exactly as it was if anything fails.</summary>
    public static VaultMoveResult Add(string cardKey, string romPath, Func<byte[], SaveFile?>? loadSave = null, Action<string>? log = null,
        Func<bool>? gameRunning = null)
    {
        using var gate = LibraryGuard.TryEnter();
        if (gate is null)
        {
            return VaultService.Fail(LibraryGuard.BusyMessage);
        }

        var plan = Plan(cardKey, romPath, loadSave, gameRunning, out var gift, out var loaded, out var provider, out var slot);
        if (!plan.Ok)
        {
            return plan;
        }

        var storage = provider!.MysteryGiftStorage;
        var before = Count(storage);
        storage.SetMysteryGift(slot, (DataMysteryGift)gift!);
        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        var write = VaultService.WriteSave(romPath, savePath, loaded.Bytes, loaded.Save, loadSave,
            after => after is IMysteryGiftStorageProvider again && Count(again.MysteryGiftStorage) == before + 1);
        if (!write.Ok)
        {
            return VaultService.Fail(write.Message);
        }

        var title = Describe(gift!, gift!.Generation, 0);
        log?.Invoke($"events: added {cardKey} ({title.SpeciesName}) to gift slot {slot + 1}; save backup {write.Backup}");
        return new VaultMoveResult(true, $"{title.Text} is in Mystery Gift slot {slot + 1}. Receive it in the game from its Mystery Gift menu.", Backup: write.Backup, Box: slot);
    }

    private static int Count(IMysteryGiftStorage storage)
    {
        var n = 0;
        for (var i = 0; i < storage.GiftCountMax; i++)
        {
            if (!storage.GetMysteryGift(i).IsEmpty)
            {
                n++;
            }
        }

        return n;
    }
}
