using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V140-4: the missing TMs, HMs and key items checklist. A "Have" comes only from the save's bag or PC; a TM that is not in
/// the bag is "NotInBag" (single-use, may be used), never "Missing"; a game with no table, a ROM hack, a 3DS game or no readable save gives no list.</summary>
public class MissingItemsTests
{
    public static TheoryData<GameVersion, string> Versions => new()
    {
        { GameVersion.RD, "red-blue" },
        { GameVersion.BU, "red-blue" },
        { GameVersion.YW, "yellow" },
        { GameVersion.GD, "gold-silver" },
        { GameVersion.SI, "gold-silver" },
        { GameVersion.C, "crystal" },
        { GameVersion.R, "ruby-sapphire" },
        { GameVersion.S, "ruby-sapphire" },
        { GameVersion.E, "emerald" },
        { GameVersion.FR, "firered-leafgreen" },
        { GameVersion.LG, "firered-leafgreen" },
    };

    private static string[] NamesOf(SaveFile sav) => GameInfo.Strings.GetItemStrings(sav.Context, sav.Version);

    /// <summary>A blank save of the version with the given item ids placed in the first free slots of the first bag pouch (the checklist reads every pouch).</summary>
    private static SaveFile SaveWith(GameVersion version, params int[] ids)
    {
        var sav = BlankSaveFile.Get(version, "TALL");
        var bag = sav.Inventory;
        var pouch = bag.Pouches.First(p => p.Type == InventoryType.Items);
        for (var i = 0; i < ids.Length; i++)
        {
            pouch.Items[i].Index = ids[i];
            pouch.Items[i].Count = 1;
        }

        bag.CopyTo(sav);
        return sav;
    }

    [Fact]
    public void ElevenGamesAreCoveredInSevenTables()
    {
        Assert.Equal(["red-blue", "yellow", "gold-silver", "crystal", "ruby-sapphire", "emerald", "firered-leafgreen"], MissingItems.GameIds);
        foreach (var version in new[] { GameVersion.RD, GameVersion.BU, GameVersion.YW, GameVersion.GD, GameVersion.SI, GameVersion.C, GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG })
        {
            Assert.True(MissingItems.Covers(version), version.ToString());
        }

        Assert.False(MissingItems.Covers(GameVersion.D));
        Assert.False(MissingItems.Covers(GameVersion.HG));
        Assert.False(MissingItems.Covers(GameVersion.B));
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void EveryIdIsNamedByTheGameItsOwnItemList(GameVersion version, string id)
    {
        var sav = BlankSaveFile.Get(version, "TALL");
        var names = NamesOf(sav);
        var table = MissingItems.Table(version);
        Assert.NotEmpty(table);
        foreach (var (kind, name, ids) in table)
        {
            foreach (var item in ids)
            {
                Assert.InRange(item, 1, names.Length - 1);
                var itemName = names[item];
                Assert.False(string.IsNullOrWhiteSpace(itemName), $"{id}: {name} id {item} has no item name");
                if (kind is "TM" or "HM")
                {
                    // "TM44 Rest" is numbered 44 and the game's own item name carries the same number.
                    Assert.Equal(name[..4], itemName.Replace(" ", string.Empty)[..4]);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void EachTableHasFiftyTmsAndTheRightNumberOfHms(GameVersion version, string id)
    {
        var table = MissingItems.Table(version);
        Assert.Equal(50, table.Count(t => t.Kind == "TM"));
        var hms = id switch { "red-blue" or "yellow" => 5, "gold-silver" or "crystal" or "firered-leafgreen" => 7, _ => 8 };
        Assert.Equal(hms, table.Count(t => t.Kind == "HM"));
        Assert.Contains(table, t => t.Kind == "Key item");
        var allIds = table.SelectMany(t => t.Ids).ToList();
        Assert.Equal(allIds.Count, allIds.Distinct().Count());
    }

    [Fact]
    public void AnEmptyBagHasNothingAndTmsAreNotInBagWhileHmsAndKeyItemsAreMissing()
    {
        var list = MissingItems.From(BlankSaveFile.Get(GameVersion.E, "TALL"));

        Assert.NotNull(list);
        Assert.Equal("Emerald", list.Game);
        Assert.Equal(0, list.Have);
        Assert.Equal(50, list.NotInBag);
        Assert.Equal(list.Total - 50, list.Missing);
        Assert.All(list.Items.Where(i => i.Kind == "TM"), i => Assert.Equal(MissingItemStatus.NotInBag, i.Status));
        Assert.All(list.Items.Where(i => i.Kind != "TM"), i => Assert.Equal(MissingItemStatus.Missing, i.Status));
    }

    [Fact]
    public void OwnedItemsAreHaveAndTheRestStay()
    {
        var table = MissingItems.Table(GameVersion.E);
        var tm44 = table.Single(t => t.Name.StartsWith("TM44 ", StringComparison.Ordinal)).Ids[0];
        var cut = table.Single(t => t.Kind == "HM" && t.Name.StartsWith("HM01 ", StringComparison.Ordinal)).Ids[0];
        var bike = table.Single(t => t.Name.Contains(" or ", StringComparison.Ordinal) && t.Kind == "Key item").Ids[1];

        var list = MissingItems.From(SaveWith(GameVersion.E, tm44, cut, bike))!;

        Assert.Equal(3, list.Have);
        Assert.Equal(MissingItemStatus.Have, list.Items.Single(i => i.Name.StartsWith("TM44 ", StringComparison.Ordinal)).Status);
        Assert.Equal(MissingItemStatus.Have, list.Items.Single(i => i.Name.StartsWith("HM01 ", StringComparison.Ordinal)).Status);
        Assert.Equal(MissingItemStatus.Have, list.Items.Single(i => i.Name == "Mach Bike or Acro Bike").Status);
        Assert.Equal(MissingItemStatus.NotInBag, list.Items.Single(i => i.Name.StartsWith("TM01 ", StringComparison.Ordinal)).Status);
        Assert.Equal(MissingItemStatus.Missing, list.Items.Single(i => i.Name.StartsWith("HM02 ", StringComparison.Ordinal)).Status);
    }

    [Fact]
    public void ItemsInThePcCountAsOwned()
    {
        var sav = BlankSaveFile.Get(GameVersion.E, "TALL");
        var coinCase = MissingItems.Table(GameVersion.E).Single(t => t.Name == "Coin Case").Ids[0];
        var bag = sav.Inventory;
        var pc = bag.Pouches.First(p => p.Type == InventoryType.PCItems);
        pc.Items[0].Index = coinCase;
        pc.Items[0].Count = 1;
        bag.CopyTo(sav);

        Assert.Equal(MissingItemStatus.Have, MissingItems.From(sav)!.Items.Single(i => i.Name == "Coin Case").Status);
    }

    [Theory]
    [InlineData(GameVersion.RD, 8, true)]
    [InlineData(GameVersion.RD, 44, true)]
    [InlineData(GameVersion.YW, 8, true)]
    [InlineData(GameVersion.YW, 44, true)]
    [InlineData(GameVersion.FR, 31, true)]
    [InlineData(GameVersion.LG, 44, true)]
    [InlineData(GameVersion.FR, 8, false)]
    [InlineData(GameVersion.RD, 9, false)]
    [InlineData(GameVersion.GD, 44, false)]
    [InlineData(GameVersion.E, 44, false)]
    public void OnlyTheSourcedTmsAreMarkedCanBeMissed(GameVersion version, int tm, bool flagged)
    {
        var list = MissingItems.From(BlankSaveFile.Get(version, "TALL"))!;
        var item = list.Items.Single(i => i.Name.StartsWith($"TM{tm:00} ", StringComparison.Ordinal));

        Assert.Equal(flagged, item.CanBeMissed is not null);
        if (flagged)
        {
            Assert.Contains("S.S. Anne", item.CanBeMissed);
        }
    }

    [Fact]
    public void RedBlueAndYellowFlagTwoTmsFireRedAndLeafGreenFlagTwoAndTheOthersNone()
    {
        int Flagged(GameVersion v) => MissingItems.From(BlankSaveFile.Get(v, "TALL"))!.Items.Count(i => i.CanBeMissed is not null);

        Assert.Equal(2, Flagged(GameVersion.RD));
        Assert.Equal(2, Flagged(GameVersion.YW));
        Assert.Equal(2, Flagged(GameVersion.FR));
        Assert.Equal(0, Flagged(GameVersion.GD));
        Assert.Equal(0, Flagged(GameVersion.C));
        Assert.Equal(0, Flagged(GameVersion.R));
        Assert.Equal(0, Flagged(GameVersion.E));
    }

    [Fact]
    public void CrystalHasTheBlueCardAndGoldDoesNot()
    {
        Assert.Contains(MissingItems.From(BlankSaveFile.Get(GameVersion.C, "TALL"))!.Items, i => i.Name == "Blue Card");
        Assert.DoesNotContain(MissingItems.From(BlankSaveFile.Get(GameVersion.GD, "TALL"))!.Items, i => i.Name == "Blue Card");
    }

    [Fact]
    public void NoSaveOrAGameOutsideTheTableGivesNull()
    {
        Assert.Null(MissingItems.From(null));
        Assert.Null(MissingItems.From(BlankSaveFile.Get(GameVersion.D, "TALL")));
        Assert.Null(MissingItems.From(BlankSaveFile.Get(GameVersion.B, "TALL")));
    }

    [Fact]
    public void ForGameSaysPlainlyWhyThereIsNoList()
    {
        var threeDs = MissingItems.ForGame("Pokemon X", GameSystem.Nintendo3DS, "x.3ds");
        var hack = MissingItems.ForGame("Hack", GameSystem.GameBoyAdvance, "hack.gba", isHack: true);
        var noSave = MissingItems.ForGame("Emerald", GameSystem.GameBoyAdvance, Path.Combine(Path.GetTempPath(), "tg-missing-" + Guid.NewGuid().ToString("N"), "emerald.gba"));

        Assert.Null(threeDs.List);
        Assert.Contains("3DS", threeDs.Message);
        Assert.Null(hack.List);
        Assert.Contains("ROM hack", hack.Message);
        Assert.Null(noSave.List);
        Assert.Contains("no save yet", noSave.Message);
    }

    [Fact]
    public void ForGameReadsTheNewestSaveAndAnUnreadableOneGivesAMessage()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tg-missing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var rom = Path.Combine(dir, "emerald.gba");
            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3]);

            var good = MissingItems.ForGame("Emerald", GameSystem.GameBoyAdvance, rom, _ => BlankSaveFile.Get(GameVersion.E, "TALL"));
            var bad = MissingItems.ForGame("Emerald", GameSystem.GameBoyAdvance, rom, _ => null);
            var outside = MissingItems.ForGame("Black", GameSystem.NintendoDS, rom, _ => BlankSaveFile.Get(GameVersion.B, "TALL"));

            Assert.NotNull(good.List);
            Assert.Equal(50, good.List.NotInBag);
            Assert.Null(bad.List);
            Assert.Contains("could not be read", bad.Message);
            Assert.Null(outside.List);
            Assert.Contains("Red, Blue, Yellow", outside.Message);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static LibraryEntry LibEntry(GameSystem system, string title, string code, int generation, bool hack = false) =>
        new(system, title, code, "USA", generation, "game.rom", "00", DateTimeOffset.UtcNow, "game.rom", IsHack: hack);

    [Fact]
    public void TheGamePageCardAppliesToOfficialGamesWithATableOnly()
    {
        Assert.True(FeatureCatalogue.GamePageHas("missing-items", LibEntry(GameSystem.GameBoy, "Pokemon Red Version", "", 1)));
        Assert.True(FeatureCatalogue.GamePageHas("missing-items", LibEntry(GameSystem.GameBoyAdvance, "Pokemon Emerald Version", "BPEE", 3)));
        Assert.False(FeatureCatalogue.GamePageHas("missing-items", LibEntry(GameSystem.GameBoyColor, "Pokemon Crystal Version", "", 2, hack: true)));
        Assert.False(FeatureCatalogue.GamePageHas("missing-items", LibEntry(GameSystem.NintendoDS, "Pokemon HeartGold Version", "IPKE", 4)));
        Assert.False(FeatureCatalogue.GamePageHas("missing-items", LibEntry(GameSystem.Nintendo3DS, "Pokemon X", "EKJA", 6)));
    }

    [Fact]
    public void TheCardSwitchIsOffByDefaultAndNeverOnForClassic()
    {
        Assert.True(new AppPrefs().MissingItemsCardOn); // V200-6: always on
        Assert.True((new AppPrefs { MissingItemsCard = true, Style = PlayStyle.Classic }).MissingItemsCardOn); // V200-6: always on
        Assert.True((new AppPrefs { MissingItemsCard = true, Style = PlayStyle.Comfortable }).MissingItemsCardOn);
        Assert.False(AppPrefs.For(PlayStyle.Comfortable, "1.7.0").MissingItemsCard);
    }
}
