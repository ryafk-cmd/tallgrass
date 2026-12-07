using System.Security.Cryptography;
using PKHeX.Core;

namespace Tallgrass.Core;

/// <summary>How <see cref="BoxTidy"/> orders the Pokémon in a save's boxes. Eggs always go last.</summary>
public enum BoxTidyOrder
{
    DexNumber,
    Name,
    Level,
}

/// <summary>One box slot as the tidy preview shows it. <see cref="Species"/> 0 is an empty slot.</summary>
public sealed record BoxTidySlot(int Box, int Slot, ushort Species, byte Form, int Level, bool IsEgg, bool IsShiny, bool Protected);

/// <summary>What a tidy would do, read from the save without writing it. <see cref="SaveSha256"/> ties a later
/// <see cref="BoxTidy.Apply"/> to exactly this save.</summary>
public sealed record BoxTidyPreview(bool Ok, string Message, string SaveSha256 = "", int Generation = 0, int BoxSlotCount = 0,
    IReadOnlyList<string>? BoxNames = null, IReadOnlyList<BoxTidySlot>? Before = null, IReadOnlyList<BoxTidySlot>? After = null,
    int Pokemon = 0, int Moved = 0, IReadOnlyList<int>? ChangedBoxes = null);

/// <summary>A tidy or an undo. <see cref="Backup"/> is the save-history file holding the save as it was before; <see cref="SaveSha256"/>
/// is the save's hash after the write, which <see cref="BoxTidy.Undo"/> checks so it never throws away later play.</summary>
public sealed record BoxTidyResult(bool Ok, string Message, string? Backup = null, string SaveSha256 = "");

/// <summary>Task V148-4: sorts a Gen 3-5 save's boxes by National Dex number, name or level. The preview reads only; the tidy backs the save up
/// into its history, writes atomically and reads back (the Vault editor's path, <see cref="VaultService.WriteSave"/>); undo restores that backup.
/// The party is never touched and slots the game protects stay where they are.</summary>
public static class BoxTidy
{
    public const string ChangedMessage = "Your save changed since this preview. Look at the new preview before tidying.";

    /// <summary>V149-1: Apply and Undo never write a save under test-games/ (Ryan's own dumps), even though the library copy is all they reach.</summary>
    public const string TestGamesMessage = "This game is in a test-games folder, which Tallgrass never writes to; the save was not changed.";

    /// <summary>Box tidy covers Gen 3 to 5 saves (the generations its tests and real-save check cover).</summary>
    public static bool AppliesTo(int generation) => generation is >= 3 and <= 5;

    public static string NotCovered(int generation) =>
        $"Box tidy covers Gen 3 to 5 saves (Ruby to White 2). This is a Gen {generation} save, so its boxes are left as they are.";

    public static string OrderName(BoxTidyOrder order) => order switch
    {
        BoxTidyOrder.Name => "Name (A to Z)",
        BoxTidyOrder.Level => "Level (highest first)",
        _ => "Pokédex number",
    };

    /// <summary>What tidying <paramref name="box"/> (null = every box) of the game's save in <paramref name="order"/> would change. Writes nothing.</summary>
    public static BoxTidyPreview Preview(string romPath, BoxTidyOrder order, int? box = null, Func<byte[], SaveFile?>? loadSave = null)
    {
        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (VaultService.Load(savePath, loadSave) is not { } loaded)
        {
            return new BoxTidyPreview(false, "There is no save Tallgrass can read for this game. Play it and save once, then come back.");
        }

        var sav = loaded.Save;
        if (!AppliesTo(sav.Generation))
        {
            return new BoxTidyPreview(false, NotCovered(sav.Generation), Generation: sav.Generation);
        }

        if (box is { } b && (b < 0 || b >= sav.BoxCount))
        {
            return new BoxTidyPreview(false, $"This save has boxes 1 to {sav.BoxCount}.", Generation: sav.Generation);
        }

        var before = Slots(sav);
        var pokemon = before.Count(s => s.Species != 0 && InRange(s.Box, box) && !s.Protected);
        var moved = Arrange(sav, order, box);
        var after = Slots(sav);
        var changed = before.Zip(after).Where(p => p.First != p.Second).Select(p => p.First.Box).Distinct().Order().ToList();
        var names = Enumerable.Range(0, sav.BoxCount).Select(i => BoxName(sav, i)).ToList();
        var message = pokemon == 0 ? "There are no Pokémon in " + (box is { } one ? names[one] : "this save's boxes") + " to tidy."
            : moved == 0 ? "These boxes are already in this order. Nothing would change."
            : $"{moved} of {pokemon} Pokémon would move, in {changed.Count} {(changed.Count == 1 ? "box" : "boxes")}. Nothing is written until you tidy.";
        return new BoxTidyPreview(true, message, Hash(loaded.Bytes), sav.Generation, sav.BoxSlotCount, names, before, after, pokemon, moved, changed);
    }

    /// <summary>Tidies the save as <see cref="Preview"/> showed it. Refuses while a game is open or when the save is not the previewed one
    /// (<paramref name="expectedSha256"/>). Backup first, atomic write, read-back; any failure leaves the save as it was.</summary>
    public static BoxTidyResult Apply(string romPath, BoxTidyOrder order, int? box, string expectedSha256, Func<byte[], SaveFile?>? loadSave = null,
        Action<string>? log = null, Func<bool>? gameRunning = null)
    {
        using var gate = LibraryGuard.TryEnter();
        if (gate is null)
        {
            return new BoxTidyResult(false, LibraryGuard.BusyMessage);
        }

        if (TestGamesGuard.IsUnderTestGames(romPath))
        {
            return new BoxTidyResult(false, TestGamesMessage);
        }

        if (VaultService.GameOpen(gameRunning, romPath))
        {
            return new BoxTidyResult(false, VaultService.GameRunningMessage);
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (VaultService.Load(savePath, loadSave) is not { } loaded)
        {
            return new BoxTidyResult(false, "There is no save Tallgrass can read for this game; nothing was changed.");
        }

        if (!string.Equals(Hash(loaded.Bytes), expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            return new BoxTidyResult(false, ChangedMessage);
        }

        var sav = loaded.Save;
        if (!AppliesTo(sav.Generation))
        {
            return new BoxTidyResult(false, NotCovered(sav.Generation));
        }

        var stored = Stored(sav);
        var moved = Arrange(sav, order, box);
        if (moved == 0)
        {
            return new BoxTidyResult(false, "These boxes are already in this order; the save was not changed.");
        }

        var expected = Layout(sav);
        var write = VaultService.WriteSave(romPath, savePath, loaded.Bytes, sav, loadSave,
            after => Layout(after).SequenceEqual(expected) && Stored(after).SequenceEqual(stored));
        if (!write.Ok)
        {
            return new BoxTidyResult(false, write.Message);
        }

        var now = Hash(File.ReadAllBytes(savePath));
        log?.Invoke($"box tidy: {Path.GetFileName(romPath)} by {order}, {(box is { } b ? $"box {b + 1}" : "all boxes")}, {moved} moved; save backup {write.Backup}");
        return new BoxTidyResult(true, $"Tidied: {moved} Pokémon moved. The save as it was is kept in its history as {write.Backup}.", write.Backup, now);
    }

    /// <summary>Puts back the save a tidy backed up. Refuses when the save changed after the tidy (<paramref name="tidiedSha256"/>), since
    /// that would throw away later play; the save history still has every copy.</summary>
    public static BoxTidyResult Undo(string romPath, string backup, string tidiedSha256, Func<bool>? gameRunning = null, Action<string>? log = null)
    {
        using var gate = LibraryGuard.TryEnter();
        if (gate is null)
        {
            return new BoxTidyResult(false, LibraryGuard.BusyMessage);
        }

        if (TestGamesGuard.IsUnderTestGames(romPath))
        {
            return new BoxTidyResult(false, TestGamesMessage);
        }

        if (VaultService.GameOpen(gameRunning, romPath))
        {
            return new BoxTidyResult(false, VaultService.GameRunningMessage);
        }

        var savePath = LibrarySavePaths.BatterySavePath(romPath);
        if (!File.Exists(savePath) || !string.Equals(Hash(File.ReadAllBytes(savePath)), tidiedSha256, StringComparison.OrdinalIgnoreCase))
        {
            return new BoxTidyResult(false, "The save changed after the tidy, so Undo would lose that play. Library care > Save history still has the copy from before the tidy.");
        }

        var history = new SaveHistory(LibrarySavePaths.HistoryFolder(romPath));
        var version = history.ListVersions().FirstOrDefault(v => string.Equals(v.FileName, backup, StringComparison.OrdinalIgnoreCase));
        if (version is null)
        {
            return new BoxTidyResult(false, $"The backup {backup} is no longer in the save history; the save was not changed.");
        }

        try
        {
            history.Restore(savePath, version);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new BoxTidyResult(false, $"The backup could not be put back ({ex.Message}); the save history still has it.");
        }

        var now = Hash(File.ReadAllBytes(savePath));
        if (!string.Equals(now, version.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            return new BoxTidyResult(false, $"The save did not read back as the backup; restore {backup} from Library care > Save history.");
        }

        log?.Invoke($"box tidy: undone for {Path.GetFileName(romPath)} from {backup}");
        return new BoxTidyResult(true, "Undone: the boxes are back as they were before the tidy.", backup, now);
    }

    /// <summary>Re-orders the boxes in memory; returns how many Pokémon changed slot. Protected slots and their Pokémon stay put.</summary>
    internal static int Arrange(SaveFile sav, BoxTidyOrder order, int? box)
    {
        var free = new List<(int Box, int Slot)>();
        var mons = new List<(PKM Pk, int Box, int Slot)>();
        for (var b = 0; b < sav.BoxCount; b++)
        {
            if (!InRange(b, box))
            {
                continue;
            }

            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                if (sav.IsBoxSlotOverwriteProtected(b, s))
                {
                    continue;
                }

                free.Add((b, s));
                var pk = sav.GetBoxSlotAtIndex(b, s);
                if (pk.Species != 0)
                {
                    mons.Add((pk, b, s));
                }
            }
        }

        var sorted = Sort(mons, order).ToList();
        var moved = 0;
        for (var i = 0; i < free.Count; i++)
        {
            var (b, s) = free[i];
            if (i < sorted.Count)
            {
                if (sorted[i].Box != b || sorted[i].Slot != s)
                {
                    moved++;
                    sav.SetBoxSlotAtIndex(sorted[i].Pk, b, s, AsIs);
                }
            }
            else if (sav.GetBoxSlotAtIndex(b, s).Species != 0)
            {
                sav.SetBoxSlotAtIndex(sav.BlankPKM, b, s, AsIs);
            }
        }

        return moved;
    }

    private static readonly EntityImportSettings AsIs = new(EntityImportOption.Disable, EntityImportOption.Disable, EntityImportOption.Disable);

    private static IEnumerable<(PKM Pk, int Box, int Slot)> Sort(List<(PKM Pk, int Box, int Slot)> mons, BoxTidyOrder order)
    {
        // OrderBy is stable, so ties keep their old order; eggs go last in their old order.
        var first = mons.OrderBy(m => m.Pk.IsEgg);
        return order switch
        {
            BoxTidyOrder.Name => first.ThenBy(m => m.Pk.IsEgg ? "" : PKHeX.Core.SpeciesName.GetSpeciesName(m.Pk.Species, (int)LanguageID.English), StringComparer.OrdinalIgnoreCase)
                .ThenBy(m => m.Pk.IsEgg ? 0 : m.Pk.Form),
            BoxTidyOrder.Level => first.ThenByDescending(m => m.Pk.IsEgg ? 0 : m.Pk.CurrentLevel).ThenBy(m => m.Pk.IsEgg ? 0 : m.Pk.Species),
            _ => first.ThenBy(m => m.Pk.IsEgg ? 0 : m.Pk.Species).ThenBy(m => m.Pk.IsEgg ? 0 : m.Pk.Form),
        };
    }

    private static bool InRange(int b, int? box) => box is null || box == b;

    private static List<BoxTidySlot> Slots(SaveFile sav)
    {
        var slots = new List<BoxTidySlot>(sav.BoxCount * sav.BoxSlotCount);
        for (var b = 0; b < sav.BoxCount; b++)
        {
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                var pk = sav.GetBoxSlotAtIndex(b, s);
                slots.Add(pk.Species == 0
                    ? new BoxTidySlot(b, s, 0, 0, 0, false, false, sav.IsBoxSlotOverwriteProtected(b, s))
                    : new BoxTidySlot(b, s, pk.Species, pk.Form, pk.CurrentLevel, pk.IsEgg, pk.IsShiny, sav.IsBoxSlotOverwriteProtected(b, s)));
            }
        }

        return slots;
    }

    /// <summary>Each box slot's Pokémon bytes in slot order ("" for empty): the read-back must match the arranged save exactly.</summary>
    private static List<string> Layout(SaveFile sav)
    {
        var layout = new List<string>(sav.BoxCount * sav.BoxSlotCount);
        for (var b = 0; b < sav.BoxCount; b++)
        {
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                var pk = sav.GetBoxSlotAtIndex(b, s);
                layout.Add(pk.Species == 0 ? "" : Convert.ToHexString(pk.Data[..pk.SIZE_STORED]));
            }
        }

        return layout;
    }

    /// <summary>The box Pokémon as a sorted multiset of their bytes: a tidy must neither lose, add nor change one.</summary>
    private static List<string> Stored(SaveFile sav) => [.. Layout(sav).Where(x => x.Length > 0).Order(StringComparer.Ordinal)];

    private static string BoxName(SaveFile sav, int box)
    {
        var name = sav is IBoxDetailName named ? named.GetBoxName(box) : "";
        return string.IsNullOrWhiteSpace(name) ? $"Box {box + 1}" : name.Trim();
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
