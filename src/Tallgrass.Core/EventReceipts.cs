using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Task V148-2: how one save stands with one gallery card.</summary>
public enum EventMark
{
    None,

    /// <summary>The save's own received flag for the card's id is set (the game's record that this card came in).</summary>
    Received,

    /// <summary>A card with this id sits in one of the save's gift slots (an album card or one waiting to be picked up).</summary>
    InSlot,
}

/// <summary>Task V148-2: the Mystery Gift events one save has received, read from the save's own received flags (indexed by card
/// id: pret/pokeplatinum MysteryGift_GetWcIDReceived) and its gift slots. <see cref="Note"/> says in one line why a save shows none
/// it could have (no save, no flags in this generation, Mystery Gift still locked); null otherwise.</summary>
public sealed record EventReceipts(int Generation, IReadOnlySet<int> ReceivedIds, IReadOnlySet<int> SlotIds, string? Note)
{
    public static EventReceipts Empty(int generation, string note) => new(generation, new HashSet<int>(), new HashSet<int>(), note);

    public EventMark Mark(EventCard card) =>
        card.Generation != Generation ? EventMark.None
        : ReceivedIds.Contains(card.CardId) ? EventMark.Received
        : SlotIds.Contains(card.CardId) ? EventMark.InSlot
        : EventMark.None;

    /// <summary>Reads (never writes) the received flags and gift slots of the save next to <paramref name="romPath"/>.</summary>
    public static EventReceipts Read(string romPath, Func<byte[], SaveFile?>? loadSave = null)
    {
        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (VaultService.Load(savePath, loadSave) is not { } found)
        {
            return Empty(0, "There is no save Tallgrass can read for this game yet.");
        }

        return Of(found.Save);
    }

    public static EventReceipts Of(SaveFile sav)
    {
        if (Flags(sav) is not { } flags)
        {
            return Empty(sav.Generation, $"A Gen {sav.Generation} save keeps no Mystery Gift record Tallgrass can read.");
        }

        var received = new HashSet<int>();
        for (var id = 0; id < flags.MysteryGiftReceivedFlagMax; id++)
        {
            if (flags.GetMysteryGiftReceivedFlag(id))
            {
                received.Add(id);
            }
        }

        var slots = new HashSet<int>();
        if (sav is IMysteryGiftStorageProvider provider)
        {
            var storage = provider.MysteryGiftStorage;
            for (var i = 0; i < storage.GiftCountMax; i++)
            {
                // A Gen 4 PGT (a gift waiting for the deliveryman) carries no card id (-1): only cards are matched.
                if (storage.GetMysteryGift(i) is { IsEmpty: false, CardID: >= 0 } gift)
                {
                    slots.Add(gift.CardID);
                }
            }
        }

        var note = sav is SAV4 { IsMysteryGiftUnlocked: false } && received.Count == 0 && slots.Count == 0
            ? "Mystery Gift is not unlocked in this save yet, so it has received no events."
            : null;
        return new EventReceipts(sav.Generation, received, slots, note);
    }

    private static IMysteryGiftFlags? Flags(SaveFile sav) => sav switch
    {
        SAV4 s => s.Mystery as IMysteryGiftFlags,
        SAV5 s => s.Mystery as IMysteryGiftFlags,
        SAV6XY s => s.MysteryGift as IMysteryGiftFlags,
        SAV6AO s => s.MysteryGift as IMysteryGiftFlags,
        SAV7SM s => s.MysteryGift as IMysteryGiftFlags,
        SAV7USUM s => s.MysteryGift as IMysteryGiftFlags,
        _ => null,
    };
}
