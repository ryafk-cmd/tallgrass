using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>Which of the games' own transfer tools a <see cref="GameTransfer"/> follows: Pal Park (a Gen 3 save into a Gen 4 save)
/// or Poke Transfer (a Gen 4 save into a Gen 5 save).</summary>
public enum GameTransferKind
{
    PalPark,
    PokeTransfer,
}

/// <summary>The dry-run report for one named transfer: what would move, the rules that apply, what would change. Nothing is written
/// to make it. <see cref="Refusal"/> is the plain-English reason when <see cref="Ok"/> is false.</summary>
public sealed record GameTransferPlan(GameTransferKind Kind, bool Ok, string Name, string? Refusal, string Species, int Level,
    string FromGame, string ToGame, IReadOnlyList<string> Lines);

/// <summary>What a transfer did. <see cref="Verified"/> is true only when the target save was read back and held the same Pokemon
/// (species, PID, OT, level, Met location) and the source slot was empty.</summary>
public sealed record GameTransferResult(bool Ok, string Message, GameTransferPlan Plan, string? Backup = null, int Box = -1, int Slot = -1,
    bool Verified = false);

/// <summary>Task V112-2/3: Pal Park (Gen 3 to Gen 4) and Poke Transfer (Gen 4 to Gen 5) as named services over
/// <see cref="VaultRoutes"/> (the rules and the converters) and <see cref="VaultService.Transfer"/> (dry run, backup of both saves,
/// deposit, withdraw, fingerprint check). This adds the exact-pair gate, the report, and a read-back of both saves; it converts
/// nothing itself. Never moves toward Home; no Eggs; a refused move changes nothing.</summary>
public static class GameTransfer
{
    /// <summary>Met location the games give a Pokemon that arrived by Pal Park (Gen 4 "Pal Park").</summary>
    public const int PalParkMetLocation = 55;

    /// <summary>Met location the games give a Pokemon that arrived by Poke Transfer (Gen 5 "Poke Transfer").</summary>
    public const int PokeTransferMetLocation = 30001;

    public static string Name(GameTransferKind kind) => kind == GameTransferKind.PalPark ? "Pal Park" : "Poke Transfer";

    public static int FromGeneration(GameTransferKind kind) => kind == GameTransferKind.PalPark ? 3 : 4;

    public static int ToGeneration(GameTransferKind kind) => FromGeneration(kind) + 1;

    private static int MetLocation(GameTransferKind kind) => kind == GameTransferKind.PalPark ? PalParkMetLocation : PokeTransferMetLocation;

    /// <summary>Dry run: the report for moving one Pokemon (a box slot, or <see cref="VaultService.Party"/>) between two games' saves.
    /// Refuses a pair that is not exactly the kind's generations (Pal Park is Gen 3 to Gen 4 only, never Gen 3 to Gen 5).</summary>
    public static GameTransferPlan Plan(GameTransferKind kind, string fromRom, int fromBox, int fromSlot, string toRom, int? toBox = null,
        int? toSlot = null, Func<byte[], SaveFile?>? loadSave = null, Func<bool>? gameRunning = null, IEnumerable<LibraryEntry>? games = null)
    {
        var name = Name(kind);
        // V200-11: the games by their catalogue titles (the library entry's, else the catalogue's), never the ROM file stem.
        var library = games as IReadOnlyList<LibraryEntry> ?? [.. games ?? []];
        var fromGame = VaultService.FromGameTitle(Path.GetFileNameWithoutExtension(fromRom), library);
        var toGame = VaultService.FromGameTitle(Path.GetFileNameWithoutExtension(toRom), library);
        GameTransferPlan Refused(string why, string species = "", int level = 0) =>
            new(kind, false, name, why, species, level, fromGame, toGame, []);

        var source = VaultService.Load(LibrarySavePaths.BatterySavePath(fromRom), loadSave);
        var target = VaultService.Load(LibrarySavePaths.BatterySavePath(toRom), loadSave);
        if (source is null || target is null)
        {
            return Refused(VaultService.CheckTransfer(fromRom, fromBox, fromSlot, toRom, toBox, toSlot, loadSave, gameRunning)
                ?? "Tallgrass cannot read one of the two saves.");
        }

        var sav = source.Value.Save;
        if (sav.Generation != FromGeneration(kind) || target.Value.Save.Generation != ToGeneration(kind))
        {
            return Refused($"{name} moves a Gen {FromGeneration(kind)} game's Pokémon into a Gen {ToGeneration(kind)} game "
                + $"(this is Gen {sav.Generation} to Gen {target.Value.Save.Generation}).");
        }

        if (VaultService.CheckTransfer(fromRom, fromBox, fromSlot, toRom, toBox, toSlot, loadSave, gameRunning) is { } refusal)
        {
            return Refused(refusal);
        }

        var pk = fromBox == VaultService.Party ? sav.GetPartySlotAtIndex(fromSlot) : sav.GetBoxSlotAtIndex(fromBox, fromSlot);
        var species = SpeciesName.GetSpeciesName(pk.Species, (int)LanguageID.English);
        var route = VaultRoutes.Find(FromGeneration(kind), ToGeneration(kind))!;
        var converted = VaultRoutes.Convert(pk, target.Value.Save);
        var lines = new List<string>
        {
            $"{species} Lv{pk.CurrentLevel} moves from {fromGame} (Gen {sav.Generation}) to {toGame} (Gen {target.Value.Save.Generation}) by {name}.",
            $"Rules: {route.Rule}",
            $"It will be marked as met at the {name} place; its Trainer, ID and moves stay.",
            $"Both saves are backed up first; {fromGame} loses the Pokémon, {toGame} gets it in the next open box slot.",
        };
        lines.AddRange(converted.Notes.Select(n => char.ToUpperInvariant(n[0]) + n[1..] + "."));
        if (kind == GameTransferKind.PalPark)
        {
            lines.Add("Not confirmed against a source: the real Pal Park may refuse Pokémon that know hidden machine moves, so Tallgrass refuses them too, to be safe.");
        }

        return new GameTransferPlan(kind, true, name, null, species, pk.CurrentLevel, fromGame, toGame, lines);
    }

    /// <summary>The party and box slots of the source save that <see cref="Plan"/> would refuse for the route's rules (Eggs, species or
    /// moves the route cannot take, the last party member), so a list can mark them before anyone picks one. Empty when either save cannot
    /// be read; does not look at the target's free space. Reads both saves once; changes nothing.</summary>
    public static HashSet<(int Box, int Slot)> Unmovable(GameTransferKind kind, string fromRom, string toRom, Func<byte[], SaveFile?>? loadSave = null)
    {
        var marked = new HashSet<(int Box, int Slot)>();
        if (VaultService.Load(LibrarySavePaths.BatterySavePath(fromRom), loadSave) is not { } source
            || VaultService.Load(LibrarySavePaths.BatterySavePath(toRom), loadSave) is not { } target)
        {
            return marked;
        }

        var sav = source.Save;
        for (var i = 0; i < sav.PartyCount; i++)
        {
            var pk = sav.GetPartySlotAtIndex(i);
            if (pk.Species != 0 && (sav.PartyCount <= 1 || VaultRoutes.Check(pk, target.Save) is not null))
            {
                marked.Add((VaultService.Party, i));
            }
        }

        for (var b = 0; b < sav.BoxCount; b++)
        {
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                var pk = sav.GetBoxSlotAtIndex(b, s);
                if (pk.Species != 0 && VaultRoutes.Check(pk, target.Save) is not null)
                {
                    marked.Add((b, s));
                }
            }
        }

        return marked;
    }

    /// <summary>Does the move: <see cref="Plan"/>, then <see cref="VaultService.Transfer"/>, then reads both saves back. A refused
    /// plan changes nothing.</summary>
    public static GameTransferResult Run(GameTransferKind kind, string libraryRoot, string fromRom, int fromBox, int fromSlot, string toRom,
        int? toBox, int? toSlot, DateTimeOffset now, Func<byte[], SaveFile?>? loadSave = null, Action<string>? log = null,
        Func<bool>? gameRunning = null)
    {
        var plan = Plan(kind, fromRom, fromBox, fromSlot, toRom, toBox, toSlot, loadSave, gameRunning);
        if (!plan.Ok)
        {
            return new GameTransferResult(false, plan.Refusal!, plan);
        }

        var before = VaultService.Load(LibrarySavePaths.BatterySavePath(fromRom), loadSave)!.Value.Save;
        var original = fromBox == VaultService.Party ? before.GetPartySlotAtIndex(fromSlot) : before.GetBoxSlotAtIndex(fromBox, fromSlot);
        var partyBefore = before.PartyCount;

        var moved = VaultService.Transfer(libraryRoot, fromRom, fromBox, fromSlot, toRom, toBox, toSlot, now, loadSave, log, gameRunning);
        if (!moved.Ok)
        {
            return new GameTransferResult(false, moved.Message, plan, moved.Backup);
        }

        var problem = ReadBack(kind, original, partyBefore, fromRom, fromBox, fromSlot, toRom, moved.Box, moved.Slot, loadSave);
        return problem is null
            ? new GameTransferResult(true, $"{plan.Species} went from {plan.FromGame} to {plan.ToGame} by {plan.Name}. {moved.Message}", plan, moved.Backup, moved.Box, moved.Slot, true)
            : new GameTransferResult(false, $"{plan.Name} wrote the saves but the read-back did not match: {problem} {moved.Message}", plan, moved.Backup, moved.Box, moved.Slot);
    }

    private static string? ReadBack(GameTransferKind kind, PKM original, int partyBefore, string fromRom, int fromBox, int fromSlot,
        string toRom, int box, int slot, Func<byte[], SaveFile?>? loadSave)
    {
        if (VaultService.Load(LibrarySavePaths.BatterySavePath(toRom), loadSave) is not { } target)
        {
            return "the target save cannot be read.";
        }

        var landed = target.Save.GetBoxSlotAtIndex(box, slot);
        if (landed.Species != original.Species || landed.PID != original.PID || landed.OriginalTrainerName != original.OriginalTrainerName
            || landed.TID16 != original.TID16 || landed.CurrentLevel != original.CurrentLevel)
        {
            return "the Pokémon in the target is not the one that left.";
        }

        if (landed.MetLocation != MetLocation(kind))
        {
            return $"its Met location is {landed.MetLocation}, expected {MetLocation(kind)}.";
        }

        if (kind == GameTransferKind.PokeTransfer && landed.HeldItem != 0)
        {
            return "it still holds an item.";
        }

        if (VaultService.Load(LibrarySavePaths.BatterySavePath(fromRom), loadSave) is not { } source)
        {
            return "the source save cannot be read.";
        }

        var gone = fromBox == VaultService.Party
            ? source.Save.PartyCount == partyBefore - 1
            : source.Save.GetBoxSlotAtIndex(fromBox, fromSlot).Species == 0;
        return gone ? null : "the Pokémon is still in the source save.";
    }
}
