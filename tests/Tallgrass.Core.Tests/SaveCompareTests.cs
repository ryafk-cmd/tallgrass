using System.Security.Cryptography;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V121-5: save compare Core. Synthetic Gen 1 and Gen 3 saves built in memory; the files-on-disk part checks that nothing is written.</summary>
public class SaveCompareTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "tg-compare-" + Guid.NewGuid().ToString("N"));

    public SaveCompareTests() => Directory.CreateDirectory(root);

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static SaveFile? Gen1(byte[] bytes) => new SAV1(bytes, LanguageID.English, GameVersion.RD);

    private static SAV1 NewRed() => new(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088 };

    private static void Put(SaveFile sav, ushort species, byte level, int slot, bool party, ushort move = 10, string? nick = null, ushort dv = 0)
    {
        var pk = sav.BlankPKM;
        pk.Species = species;
        if (pk is PK1 p1) { p1.DV16 = dv; }
        pk.CurrentLevel = level;
        pk.SetMoves([move]);
        pk.HealPP();
        pk.OriginalTrainerName = sav.OT;
        pk.TID16 = sav.TID16;
        if (nick is null)
        {
            pk.ClearNickname();
        }
        else
        {
            pk.SetNickname(nick);
        }

        pk.ResetPartyStats();
        if (party)
        {
            sav.SetPartySlotAtIndex(pk, slot);
        }
        else
        {
            sav.SetBoxSlotAtIndex(pk, 0, slot);
        }
    }

    private static SaveSnapshot Snap(SaveFile sav) => SaveCompare.Snapshot(sav.Write().ToArray(), Gen1)!;

    [Fact]
    public void IdenticalSavesGiveAnEmptyDiff()
    {
        var sav = NewRed();
        Put(sav, 4, 12, 0, party: true);
        var diff = SaveCompare.Diff(Snap(sav), Snap(sav));
        Assert.True(diff.IsEmpty);
    }

    [Fact]
    public void AddedAndGonePokemonAreListed()
    {
        var older = NewRed();
        Put(older, 4, 12, 0, party: true);
        Put(older, 19, 3, 0, party: false, dv: 0x1111);
        var newer = NewRed();
        Put(newer, 4, 12, 0, party: true);
        Put(newer, 25, 7, 0, party: false, dv: 0x2222);

        var diff = SaveCompare.Diff(Snap(older), Snap(newer));
        Assert.Equal([25], diff.Added.Select(m => m.Species));
        Assert.Equal([19], diff.Gone.Select(m => m.Species));
        Assert.Empty(diff.Changed);
        Assert.False(diff.IsEmpty);
    }

    [Fact]
    public void ALevelUpAndANewMoveAreChangesNotAddedOrGone()
    {
        var older = NewRed();
        Put(older, 4, 12, 0, party: true, move: 10);
        var newer = NewRed();
        Put(newer, 4, 14, 0, party: true, move: 52);

        var diff = SaveCompare.Diff(Snap(older), Snap(newer));
        Assert.Empty(diff.Added);
        Assert.Empty(diff.Gone);
        var change = Assert.Single(diff.Changed);
        Assert.Contains("Lv 12 to 14", change.Lines);
        Assert.Contains(change.Lines, l => l.StartsWith("Learned ", StringComparison.Ordinal));
        Assert.Contains(change.Lines, l => l.StartsWith("Forgot ", StringComparison.Ordinal));
    }

    [Fact]
    public void AnEvolutionIsOneChangedLineNotAddedAndGone()
    {
        var older = NewRed();
        Put(older, 4, 15, 0, party: true);
        var newer = NewRed();
        Put(newer, 5, 16, 0, party: true);

        var diff = SaveCompare.Diff(Snap(older), Snap(newer));
        Assert.Empty(diff.Added);
        Assert.Empty(diff.Gone);
        var change = Assert.Single(diff.Changed);
        Assert.Contains(change.Lines, l => l.StartsWith("Evolved ", StringComparison.Ordinal));
    }

    [Fact]
    public void ADifferentSpeciesWithTheSameDvsAtALowerLevelIsAnotherPokemonNotAnEvolution()
    {
        var older = NewRed();
        Put(older, 4, 30, 0, party: true, dv: 0x4444);
        var newer = NewRed();
        Put(newer, 19, 5, 0, party: true, dv: 0x4444);

        var diff = SaveCompare.Diff(Snap(older), Snap(newer));
        Assert.Equal([19], diff.Added.Select(m => m.Species));
        Assert.Equal([4], diff.Gone.Select(m => m.Species));
        Assert.Empty(diff.Changed);
    }

    [Fact]
    public void ABoxedPokemonMovedToThePartyIsNotAddedOrGone()
    {
        var older = NewRed();
        Put(older, 4, 12, 0, party: false);
        var newer = NewRed();
        Put(newer, 4, 12, 0, party: true);

        Assert.True(SaveCompare.Diff(Snap(older), Snap(newer)).IsEmpty);
    }

    [Fact]
    public void ABagItemThatChangesShowsItsCounts()
    {
        var older = NewRed();
        var newer = NewRed();
        GiveItem(newer, 4, 5);

        var diff = SaveCompare.Diff(Snap(older), Snap(newer));
        var item = Assert.Single(diff.Items);
        Assert.Equal(0, item.From);
        Assert.Equal(5, item.To);
        Assert.Equal(GameInfo.Strings.itemlist[4], item.Name);
    }

    private static void GiveItem(SaveFile sav, ushort id, int count)
    {
        var bag = sav.Inventory;
        var pouch = bag.Pouches.First(p => p.CanContain(id));
        Assert.Equal(count, pouch.GiveItem(bag, id, count));
        bag.CopyTo(sav);
    }

    [Fact]
    public void PlayTimeAndTrainerAreCompared()
    {
        var older = NewRed();
        older.PlayedHours = 3;
        var newer = NewRed();
        newer.PlayedHours = 5;
        newer.PlayedMinutes = 30;

        var diff = SaveCompare.Diff(Snap(older), Snap(newer));
        Assert.True(diff.PlayTime.Changed);
        Assert.Equal(TimeSpan.FromHours(3), diff.PlayTime.From);
        Assert.Equal(new TimeSpan(5, 30, 0), diff.PlayTime.To);
        Assert.Equal("RED", diff.TrainerFrom);
    }

    [Fact]
    public void AFieldTheFormatDoesNotStoreIsNotStoredNeverZero()
    {
        var older = Snap(NewRed());
        var noBadges = older with { BadgeCount = null };
        var diff = SaveCompare.Diff(noBadges, noBadges);
        Assert.False(diff.Badges.Stored);
        Assert.False(diff.Badges.Changed);

        var mixed = SaveCompare.Diff(noBadges, older with { BadgeCount = 3 });
        Assert.False(mixed.Badges.Stored);
        Assert.False(mixed.Badges.Changed);
        Assert.True(SaveCompare.Diff(older, older with { BadgeCount = 3 }).Badges.Changed);
    }

    [Fact]
    public void GenOneHasNoHeldItemsSoNoHeldItemLine()
    {
        var sav = NewRed();
        Put(sav, 4, 12, 0, party: true);
        Assert.Null(Snap(sav).Pokemon[0].HeldItem);
    }

    [Fact]
    public void AGenFourSaveReadsHeldItemsAndMoves()
    {
        var sav = new SAV4Pt(new byte[0x80000]) { OT = "PT", TID16 = 12345 };
        var pk = sav.BlankPKM;
        pk.Species = 387;
        pk.CurrentLevel = 5;
        pk.SetMoves([33]);
        pk.HeldItem = 4;
        pk.OriginalTrainerName = sav.OT;
        pk.TID16 = sav.TID16;
        pk.ResetPartyStats();
        sav.SetPartySlotAtIndex(pk, 0);

        var snap = SaveCompare.Snapshot(sav)!;
        var mon = Assert.Single(snap.Pokemon);
        Assert.Equal(GameInfo.Strings.itemlist[4], mon.HeldItem);
        Assert.Contains(GameInfo.Strings.movelist[33], mon.Moves);
    }

    [Fact]
    public void UnreadableBytesGiveNoSnapshot() =>
        Assert.Null(SaveCompare.Snapshot(new byte[] { 1, 2, 3 }));

    [Fact]
    public void VersionsListNowThenTheKeptCopiesAndReadingNeverWritesAFile()
    {
        var historyFolder = Path.Combine(root, "game.history");
        var live = Path.Combine(root, "game.sav");
        var sav = NewRed();
        Put(sav, 4, 12, 0, party: true);
        File.WriteAllBytes(live, sav.Write().ToArray());
        var history = new SaveHistory(historyFolder);
        Assert.NotNull(history.SnapshotSaveEnd(live));
        Put(sav, 25, 5, 1, party: true);
        File.WriteAllBytes(live, sav.Write().ToArray());

        var before = HashAll();
        var choices = SaveCompareService.Versions(historyFolder, live);
        Assert.Equal(2, choices.Count);
        Assert.Equal(SaveCompareService.NowLabel, choices[0].Label);
        Assert.Null(choices[0].Version);
        Assert.NotNull(choices[1].Version);

        var then = SaveCompareService.Read(choices[1], Gen1)!;
        var now = SaveCompareService.Read(choices[0], Gen1)!;
        var diff = SaveCompare.Diff(then, now);
        Assert.Equal([25], diff.Added.Select(m => m.Species));
        Assert.Equal(before, HashAll());
    }

    [Fact]
    public void OneKeptCopyAndNoLiveSaveListsOnlyThatCopy()
    {
        var historyFolder = Path.Combine(root, "solo.history");
        var live = Path.Combine(root, "solo.sav");
        File.WriteAllBytes(live, NewRed().Write().ToArray());
        new SaveHistory(historyFolder).SnapshotSaveEnd(live);
        File.Delete(live);

        var choices = SaveCompareService.Versions(historyFolder, live);
        Assert.Single(choices);
        Assert.Empty(SaveCompareService.Versions(Path.Combine(root, "none.history"), null));
    }

    private string HashAll() => string.Join(
        "|",
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(f => Path.GetFileName(f) + ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))));
}
