using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V148-4: box tidy on PKHeX blank Emerald, Platinum and Black saves in a scratch folder (never the originals), plus
/// game-made save copies. The preview writes nothing; the tidy backs up, writes and reads back; undo puts the backup back.</summary>
public class BoxTidyTests : IDisposable
{
    private static readonly Func<bool> Closed = () => false;

    private static readonly Func<bool> Open = () => true;

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-boxtidy-").FullName;

    public void Dispose()
    {
        LibraryGuard.RomOpenHook = null;
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    public static TheoryData<int> Gens => new() { 3, 4, 5 };

    // PKHeX cannot Write() a blank SAV3E or SAV4Pt (sector and block-revision errors), so each generation starts from a game-made save
    // (git-ignored fixture; the tests return early without it, like EventGalleryTests) with its boxes emptied.
    private static string Fixture(int gen) => Path.Combine(Repo(), gen switch
    {
        3 => "artifacts/v14-1a/emerald-base.sav",
        4 => "test-games/fixtures/platinum-d1-4.sav",
        _ => "artifacts/ds-fw/black/game.sav",
    });

    private static bool Have(int gen) => File.Exists(Fixture(gen));

    private static SaveFile Blank(int gen)
    {
        var sav = Loader(gen)(File.ReadAllBytes(Fixture(gen)))!;
        for (var b = 0; b < sav.BoxCount; b++)
        {
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                sav.SetBoxSlotAtIndex(sav.BlankPKM, b, s);
            }
        }

        return sav;
    }

    private static Func<byte[], SaveFile?> Loader(int gen) => gen switch
    {
        3 => b => new SAV3E(b),
        4 => b => new SAV4Pt(b),
        _ => b => new SAV5BW(b),
    };

    private static string Repo()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? "";
    }

    private static void Put(SaveFile sav, int box, int slot, ushort species, int level, bool egg = false)
    {
        var pk = sav.BlankPKM;
        pk.Species = species;
        pk.CurrentLevel = (byte)level;
        pk.PID = (uint)((species * 7919) + (box * 101) + slot + 1);
        pk.Language = (int)LanguageID.English;
        pk.IsEgg = egg;
        pk.RefreshChecksum();
        sav.SetBoxSlotAtIndex(pk, box, slot);
    }

    /// <summary>Egg first in box 1, the rest scattered over boxes 1 and 2: Bulbasaur 30, Pikachu 12, Abra 5, Zubat 30.</summary>
    private static SaveFile Scattered(int gen)
    {
        var sav = Blank(gen);
        Put(sav, 0, 0, 172, 5, egg: true);
        Put(sav, 0, 2, 1, 30);
        Put(sav, 0, 5, 25, 12);
        Put(sav, 1, 0, 63, 5);
        Put(sav, 1, 3, 41, 30);
        return sav;
    }

    private string Rom(string name, SaveFile sav) => Rom(name, sav.Write().ToArray());

    private string Rom(string name, byte[] save)
    {
        var rom = Path.Combine(root, name + ".gba");
        File.WriteAllBytes(rom, [0]);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), save);
        return rom;
    }

    private static byte[] SaveBytes(string rom) => File.ReadAllBytes(LibrarySavePaths.BatterySavePath(rom));

    private static List<(int Box, int Slot, ushort Species, bool Egg)> Filled(IEnumerable<BoxTidySlot> slots) =>
        [.. slots.Where(s => s.Species != 0).Select(s => (s.Box, s.Slot, s.Species, s.IsEgg))];

    private static List<(int Box, int Slot, ushort Species, bool Egg)> Filled(SaveFile sav)
    {
        var list = new List<(int, int, ushort, bool)>();
        for (var b = 0; b < sav.BoxCount; b++)
        {
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                var pk = sav.GetBoxSlotAtIndex(b, s);
                if (pk.Species != 0)
                {
                    list.Add((b, s, pk.Species, pk.IsEgg));
                }
            }
        }

        return list;
    }

    /// <summary>Every box Pokémon's stored bytes, sorted: a tidy must not lose, add or change one.</summary>
    private static List<string> StoredBytes(SaveFile sav)
    {
        var list = new List<string>();
        for (var b = 0; b < sav.BoxCount; b++)
        {
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                var pk = sav.GetBoxSlotAtIndex(b, s);
                if (pk.Species != 0)
                {
                    list.Add(Convert.ToHexString(pk.Data[..pk.SIZE_STORED]));
                }
            }
        }

        list.Sort(StringComparer.Ordinal);
        return list;
    }

    [Theory]
    [MemberData(nameof(Gens))]
    public void DexOrderPacksEveryBoxFromTheFrontWithEggsLast(int gen)
    {
        if (!Have(gen))
        {
            return;
        }

        var rom = Rom("dex", Scattered(gen));

        var p = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, loadSave: Loader(gen));

        Assert.True(p.Ok, p.Message);
        Assert.Equal(gen, p.Generation);
        Assert.Equal([(0, 0, (ushort)1, false), (0, 1, (ushort)25, false), (0, 2, (ushort)41, false), (0, 3, (ushort)63, false), (0, 4, (ushort)172, true)],
            Filled(p.After!));
        Assert.Equal(5, p.Pokemon);
        Assert.Equal(5, p.Moved);
        Assert.Equal([0, 1], p.ChangedBoxes!);
        Assert.Equal("5 of 5 Pokémon would move, in 2 boxes. Nothing is written until you tidy.", p.Message);
        Assert.Equal(Filled(Scattered(gen)), Filled(p.Before!));
    }

    [Theory]
    [MemberData(nameof(Gens))]
    public void NameAndLevelOrders(int gen)
    {
        if (!Have(gen))
        {
            return;
        }

        var rom = Rom("orders", Scattered(gen));

        var byName = BoxTidy.Preview(rom, BoxTidyOrder.Name, loadSave: Loader(gen));
        var byLevel = BoxTidy.Preview(rom, BoxTidyOrder.Level, loadSave: Loader(gen));

        // Abra, Bulbasaur, Pikachu, Zubat, then the egg.
        Assert.Equal([(ushort)63, (ushort)1, (ushort)25, (ushort)41, (ushort)172], Filled(byName.After!).Select(s => s.Species));
        // Level 30 ties keep Dex order (Bulbasaur before Zubat), then 12, 5, then the egg.
        Assert.Equal([(ushort)1, (ushort)41, (ushort)25, (ushort)63, (ushort)172], Filled(byLevel.After!).Select(s => s.Species));
        Assert.True(Filled(byLevel.After!)[^1].Egg);
    }

    [Theory]
    [MemberData(nameof(Gens))]
    public void OneBoxLeavesTheOtherBoxesAlone(int gen)
    {
        if (!Have(gen))
        {
            return;
        }

        var rom = Rom("one", Scattered(gen));

        var p = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, box: 1, loadSave: Loader(gen));

        Assert.True(p.Ok, p.Message);
        Assert.Equal(2, p.Pokemon);
        Assert.Equal(2, p.Moved);
        Assert.Equal([1], p.ChangedBoxes!);
        Assert.Equal(p.Before!.Where(s => s.Box != 1), p.After!.Where(s => s.Box != 1));
        Assert.Equal([(1, 0, (ushort)41, false), (1, 1, (ushort)63, false)], Filled(p.After!.Where(s => s.Box == 1)));
    }

    [Theory]
    [MemberData(nameof(Gens))]
    public void ThePreviewWritesNothing(int gen)
    {
        if (!Have(gen))
        {
            return;
        }

        var rom = Rom("look", Scattered(gen));
        var before = SaveBytes(rom);

        var p = BoxTidy.Preview(rom, BoxTidyOrder.Level, loadSave: Loader(gen));

        Assert.True(p.Ok, p.Message);
        Assert.Equal(before, SaveBytes(rom));
        Assert.False(Directory.Exists(LibrarySavePaths.HistoryFolder(rom)) && Directory.EnumerateFiles(LibrarySavePaths.HistoryFolder(rom)).Any());
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(before)), p.SaveSha256);
    }

    [Theory]
    [MemberData(nameof(Gens))]
    public void TidyWritesThePreviewedOrderKeepsEveryPokemonAndUndoPutsItBack(int gen)
    {
        if (!Have(gen))
        {
            return;
        }

        var rom = Rom("tidy", Scattered(gen));
        var original = SaveBytes(rom);
        var loader = Loader(gen);
        var p = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, loadSave: loader);
        var lines = new List<string>();

        var r = BoxTidy.Apply(rom, BoxTidyOrder.DexNumber, null, p.SaveSha256, loader, lines.Add, Closed);

        Assert.True(r.Ok, r.Message);
        Assert.Contains("5 Pokémon moved", r.Message, StringComparison.Ordinal);
        var tidied = loader(SaveBytes(rom))!;
        Assert.True(tidied.ChecksumsValid);
        Assert.Equal(Filled(p.After!), Filled(tidied));
        Assert.Equal(StoredBytes(loader(original)!), StoredBytes(tidied));
        var history = new SaveHistory(LibrarySavePaths.HistoryFolder(rom)).ListVersions();
        var backup = Assert.Single(history, v => v.FileName == r.Backup);
        Assert.Equal(original, File.ReadAllBytes(Path.Combine(LibrarySavePaths.HistoryFolder(rom), backup.FileName)));
        Assert.Single(lines);

        var u = BoxTidy.Undo(rom, r.Backup!, r.SaveSha256, Closed);

        Assert.True(u.Ok, u.Message);
        Assert.Equal(original, SaveBytes(rom));
    }

    [Theory]
    [MemberData(nameof(Gens))]
    public void TidyingAnAlreadyTidySaveChangesNothing(int gen)
    {
        if (!Have(gen))
        {
            return;
        }

        var rom = Rom("tidy2", Scattered(gen));
        var loader = Loader(gen);
        var first = BoxTidy.Apply(rom, BoxTidyOrder.DexNumber, null, BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, loadSave: loader).SaveSha256, loader, gameRunning: Closed);
        Assert.True(first.Ok, first.Message);
        var after = SaveBytes(rom);

        var p = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, loadSave: loader);
        var again = BoxTidy.Apply(rom, BoxTidyOrder.DexNumber, null, p.SaveSha256, loader, gameRunning: Closed);

        Assert.Equal(0, p.Moved);
        Assert.Equal("These boxes are already in this order. Nothing would change.", p.Message);
        Assert.False(again.Ok);
        Assert.Equal(after, SaveBytes(rom));
    }

    [Fact]
    public void AStalePreviewIsRefused()
    {
        if (!Have(3))
        {
            return;
        }

        var rom = Rom("stale", Scattered(3));
        var p = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, loadSave: Loader(3));
        var played = Scattered(3);
        Put(played, 2, 7, 150, 70);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), played.Write().ToArray());
        var now = SaveBytes(rom);

        var r = BoxTidy.Apply(rom, BoxTidyOrder.DexNumber, null, p.SaveSha256, Loader(3), gameRunning: Closed);

        Assert.False(r.Ok);
        Assert.Equal(BoxTidy.ChangedMessage, r.Message);
        Assert.Equal(now, SaveBytes(rom));
    }

    [Fact]
    public void AnOpenGameIsRefused()
    {
        if (!Have(4))
        {
            return;
        }

        var rom = Rom("open", Scattered(4));
        var before = SaveBytes(rom);
        var p = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, loadSave: Loader(4));

        var r = BoxTidy.Apply(rom, BoxTidyOrder.DexNumber, null, p.SaveSha256, Loader(4), gameRunning: Open);
        LibraryGuard.RomOpenHook = path => path == rom;
        var r2 = BoxTidy.Apply(rom, BoxTidyOrder.DexNumber, null, p.SaveSha256, Loader(4), gameRunning: Closed);

        Assert.Equal(VaultService.GameRunningMessage, r.Message);
        Assert.Equal(VaultService.GameRunningMessage, r2.Message);
        Assert.Equal(before, SaveBytes(rom));
    }

    /// <summary>V149-1: a game under a test-games folder is never tidied or undone, whatever the preview said.</summary>
    [Fact]
    public void AGameUnderTestGamesIsNeverWritten()
    {
        if (!Have(3))
        {
            return;
        }

        Directory.CreateDirectory(Path.Combine(root, "test-games"));
        var rom = Rom(Path.Combine("test-games", "guarded"), Scattered(3));
        var before = SaveBytes(rom);
        var p = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, loadSave: Loader(3));
        Assert.True(p.Ok, p.Message);

        var r = BoxTidy.Apply(rom, BoxTidyOrder.DexNumber, null, p.SaveSha256, Loader(3), gameRunning: Closed);
        var u = BoxTidy.Undo(rom, "any.sav", p.SaveSha256, Closed);

        Assert.Equal(BoxTidy.TestGamesMessage, r.Message);
        Assert.Equal(BoxTidy.TestGamesMessage, u.Message);
        Assert.False(r.Ok || u.Ok);
        Assert.Equal(before, SaveBytes(rom));
        Assert.False(Directory.Exists(LibrarySavePaths.HistoryFolder(rom)));
    }

    [Fact]
    public void UndoIsRefusedOnceTheSaveChangedAfterTheTidy()
    {
        if (!Have(5))
        {
            return;
        }

        var rom = Rom("later", Scattered(5));
        var loader = Loader(5);
        var r = BoxTidy.Apply(rom, BoxTidyOrder.Name, null, BoxTidy.Preview(rom, BoxTidyOrder.Name, loadSave: loader).SaveSha256, loader, gameRunning: Closed);
        Assert.True(r.Ok, r.Message);
        var played = loader(SaveBytes(rom))!;
        Put(played, 3, 0, 150, 70);
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), played.Write().ToArray());
        var now = SaveBytes(rom);

        var u = BoxTidy.Undo(rom, r.Backup!, r.SaveSha256, Closed);

        Assert.False(u.Ok);
        Assert.Contains("changed after the tidy", u.Message, StringComparison.Ordinal);
        Assert.Equal(now, SaveBytes(rom));
    }

    [Theory]
    [MemberData(nameof(Gens))]
    public void BoxNamesComeFromTheSave(int gen)
    {
        if (!Have(gen))
        {
            return;
        }

        var sav = Scattered(gen);
        Assert.IsAssignableFrom<IBoxDetailName>(sav);
        ((IBoxDetailName)sav).SetBoxName(0, "Keepers");
        var rom = Rom("names", sav);

        var p = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, loadSave: Loader(gen));

        Assert.Equal(sav.BoxCount, p.BoxNames!.Count);
        Assert.Equal("Keepers", p.BoxNames[0]);
        Assert.All(p.BoxNames, n => Assert.False(string.IsNullOrWhiteSpace(n)));
    }

    [Fact]
    public void EmptyBoxesAndBadBoxNumbersSayWhy()
    {
        if (!Have(3))
        {
            return;
        }

        var rom = Rom("empty", Blank(3));

        var empty = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, loadSave: Loader(3));
        var bad = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, box: 14, loadSave: Loader(3));

        Assert.True(empty.Ok);
        Assert.Equal(0, empty.Pokemon);
        Assert.Equal("There are no Pokémon in this save's boxes to tidy.", empty.Message);
        Assert.False(bad.Ok);
        Assert.Equal("This save has boxes 1 to 14.", bad.Message);
    }

    [Fact]
    public void Gen2AndMissingSavesAreRefused()
    {
        var rom = Rom("crystal", [1, 2, 3]);

        var gen2 = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, loadSave: _ => new SAV2(LanguageID.English, GameVersion.C));
        var none = BoxTidy.Preview(Path.Combine(root, "nosave.gba"), BoxTidyOrder.DexNumber);

        Assert.False(gen2.Ok);
        Assert.Equal(BoxTidy.NotCovered(2), gen2.Message);
        Assert.False(none.Ok);
        Assert.Equal([1, 2, 3], SaveBytes(rom));
    }

    public static TheoryData<int, string> RealSaves => new()
    {
        { 3, "artifacts/v14-1a/emerald-base.sav" },
        { 4, "test-games/fixtures/platinum-d1-4.sav" },
        { 5, "artifacts/ds-fw/black/game.sav" },
    };

    /// <summary>Plan step 6: copies of game-made saves (never the originals) get three Pokémon placed by PKHeX in box 2, are tidied
    /// through Apply and must read back with valid checksums and the same Pokémon bytes; undo gives the copy back byte for byte.
    /// Whether each game then loads the tidied boxes in play is UNVERIFIED.</summary>
    [Theory]
    [MemberData(nameof(RealSaves))]
    public void GameMadeSaveCopiesTidyAndUndo(int gen, string relative)
    {
        var source = Path.Combine(Repo(), relative);
        if (!File.Exists(source))
        {
            return;
        }

        var loader = Loader(gen);
        var sav = loader(File.ReadAllBytes(source))!;
        Assert.True(sav.ChecksumsValid);
        Put(sav, 1, 9, 63, 5);
        Put(sav, 1, 2, 41, 30);
        Put(sav, 1, 5, 1, 12);
        var rom = Rom("real" + gen, sav);
        var original = SaveBytes(rom);

        var p = BoxTidy.Preview(rom, BoxTidyOrder.DexNumber, loadSave: loader);
        Assert.True(p.Ok, p.Message);
        Assert.True(p.Moved > 0);
        var r = BoxTidy.Apply(rom, BoxTidyOrder.DexNumber, null, p.SaveSha256, loader, gameRunning: Closed);

        Assert.True(r.Ok, r.Message);
        var tidied = loader(SaveBytes(rom))!;
        Assert.True(tidied.ChecksumsValid);
        Assert.Equal(Filled(p.After!), Filled(tidied));
        Assert.Equal(StoredBytes(loader(original)!), StoredBytes(tidied));
        Assert.Equal(Filled(loader(original)!).Count, Filled(tidied).Count);

        var u = BoxTidy.Undo(rom, r.Backup!, r.SaveSha256, Closed);
        Assert.True(u.Ok, u.Message);
        Assert.Equal(original, SaveBytes(rom));
    }
}
