using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>One party or box slot as the Vault window shows it. Species 0 is an empty slot.</summary>
public sealed record VaultSlotView(int Species, string Name, int Level, bool Shiny, bool Egg)
{
    public bool Empty => Species == 0;

    /// <summary>"Pikachu Lv12", "Egg", "" for an empty slot.</summary>
    public string Label => Empty ? "" : Egg ? "Egg" : $"{Name} Lv{Level}{(Shiny ? " shiny" : "")}";
}

/// <summary>A game's save as the Vault window shows it: its party and every box (read only; nothing is written).</summary>
public sealed record VaultSaveView(string RomPath, string Title, int Generation, IReadOnlyList<VaultSlotView> Party,
    IReadOnlyList<IReadOnlyList<VaultSlotView>> Boxes)
{
    public int BoxCount => Boxes.Count;

    public int SlotsPerBox => Boxes.Count == 0 ? 0 : Boxes[0].Count;
}

/// <summary>Task V15-6: what the Vault window needs beyond V15-4/5's deposit and withdraw: reading a save for display, a dry-run check
/// for a save-to-save drag, and the drag itself (through the Vault, so a half-done move is never a lost Pokemon).</summary>
public static partial class VaultService
{
    /// <summary>The party and boxes of the game at <paramref name="romPath"/>'s save, or null when there is no save Tallgrass can read.</summary>
    public static VaultSaveView? ReadSave(string romPath, Func<byte[], SaveFile?>? loadSave = null)
    {
        if (Load(LibrarySavePaths.BatterySavePath(romPath), loadSave) is not { } loaded)
        {
            return null;
        }

        var sav = loaded.Save;
        var party = new List<VaultSlotView>();
        for (var i = 0; i < sav.PartyCount; i++)
        {
            party.Add(View(sav.GetPartySlotAtIndex(i)));
        }

        var boxes = new List<IReadOnlyList<VaultSlotView>>();
        for (var b = 0; b < sav.BoxCount; b++)
        {
            var slots = new List<VaultSlotView>();
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                slots.Add(View(sav.GetBoxSlotAtIndex(b, s)));
            }

            boxes.Add(slots);
        }

        return new VaultSaveView(romPath, Path.GetFileNameWithoutExtension(romPath), sav.Generation, party, boxes);
    }

    private static VaultSlotView View(PKM pk) => pk.Species == 0
        ? new VaultSlotView(0, "", 0, false, false)
        : new VaultSlotView(pk.Species, PKHeX.Core.SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English), pk.CurrentLevel, pk.IsShiny, pk.IsEgg);

    /// <summary>Dry run of <see cref="Transfer"/>: the plain-English reason a drag from one game's save to another's would be
    /// refused, or null. Changes nothing.</summary>
    public static string? CheckTransfer(string fromRom, int fromBox, int fromSlot, string toRom, int? toBox = null, int? toSlot = null,
        Func<byte[], SaveFile?>? loadSave = null, Func<bool>? gameRunning = null)
    {
        if (GameOpen(gameRunning, fromRom, toRom))
        {
            return GameRunningMessage;
        }

        if (string.Equals(Path.GetFullPath(fromRom), Path.GetFullPath(toRom), StringComparison.OrdinalIgnoreCase))
        {
            return "That is the same game's save. Move it to another game, or into the Vault.";
        }

        if (Load(LibrarySavePaths.BatterySavePath(fromRom), loadSave) is not { } source)
        {
            return $"There is no save Tallgrass can read for {Path.GetFileNameWithoutExtension(fromRom)}.";
        }

        var sav = source.Save;
        var pk = fromBox == Party
            ? fromSlot >= 0 && fromSlot < sav.PartyCount ? sav.GetPartySlotAtIndex(fromSlot) : null
            : fromBox >= 0 && fromBox < sav.BoxCount && fromSlot >= 0 && fromSlot < sav.BoxSlotCount ? sav.GetBoxSlotAtIndex(fromBox, fromSlot) : null;
        if (pk is null || pk.Species == 0)
        {
            return "There is no Pokémon in that slot.";
        }

        if (fromBox == Party && sav.PartyCount <= 1)
        {
            return "That is the last Pokémon in the party; the game needs at least one.";
        }

        if (Load(LibrarySavePaths.BatterySavePath(toRom), loadSave) is not { } target)
        {
            return $"There is no save Tallgrass can read for {Path.GetFileNameWithoutExtension(toRom)}.";
        }

        var refusal = VaultRoutes.Check(pk, target.Save);
        if (refusal is not null)
        {
            return $"{PKHeX.Core.SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English)} cannot move from Gen {pk.Format} into this Gen {target.Save.Generation} save. {refusal}";
        }

        if (toBox is { } b && toSlot is { } s)
        {
            if (b < 0 || b >= target.Save.BoxCount || s < 0 || s >= target.Save.BoxSlotCount)
            {
                return $"Box {b + 1} slot {s + 1} does not exist in this save.";
            }

            if (target.Save.GetBoxSlotAtIndex(b, s).Species != 0)
            {
                return $"Box {b + 1} slot {s + 1} already holds a Pokémon.";
            }
        }
        else if (target.Save.NextOpenBoxSlot() < 0)
        {
            return "Every box in this save is full.";
        }

        return null;
    }

    /// <summary>Moves one Pokemon straight from one game's save to another's: checked first (a refused move changes nothing), then
    /// deposited into the Vault (source save backed up) and withdrawn into the target (target save backed up). If the withdraw
    /// fails after the deposit the Pokemon is safe in the Vault and the message says so.</summary>
    public static VaultMoveResult Transfer(string libraryRoot, string fromRom, int fromBox, int fromSlot, string toRom,
        int? toBox, int? toSlot, DateTimeOffset now, Func<byte[], SaveFile?>? loadSave = null, Action<string>? log = null,
        Func<bool>? gameRunning = null)
    {
        if (CheckTransfer(fromRom, fromBox, fromSlot, toRom, toBox, toSlot, loadSave, gameRunning) is { } refusal)
        {
            return Fail(refusal);
        }

        using var gate = LibraryGuard.TryEnter(); // held across both halves; the deposit and withdraw below re-enter it
        if (gate is null)
        {
            return Fail(LibraryGuard.BusyMessage);
        }

        var deposit = DepositCore(libraryRoot, fromRom, fromBox, fromSlot, now, loadSave, log, gameRunning, recordVaultStop: false);
        if (!deposit.Ok)
        {
            return deposit;
        }

        var withdraw = WithdrawCore(libraryRoot, deposit.Entry!.Id, toRom, toBox, toSlot, loadSave, log, gameRunning, dryRun: false, now);
        if (!withdraw.Ok)
        {
            return new VaultMoveResult(false,
                $"{deposit.Entry.SpeciesName} left {Path.GetFileNameWithoutExtension(fromRom)} but could not go into {Path.GetFileNameWithoutExtension(toRom)}: {withdraw.Message} It is safe in the Vault ({deposit.Entry.Id}); open the Vault page to put it into a game.",
                deposit.Entry, deposit.Backup);
        }

        return new VaultMoveResult(true,
            $"{withdraw.Message} It came from {Path.GetFileNameWithoutExtension(fromRom)}. Backups: {deposit.Backup} and {withdraw.Backup}.",
            withdraw.Entry, withdraw.Backup, withdraw.Box, withdraw.Slot);
    }
}
