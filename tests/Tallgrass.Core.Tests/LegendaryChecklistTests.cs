using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V139-3: the legendary and one-time encounter checklist. A tick comes only from the save (Pokedex caught flag, party or
/// box); a game with no table, a ROM hack, a missing or unreadable save gives no list.</summary>
public class LegendaryChecklistTests
{
    // A parameterless SAV4HGSS has an empty buffer and no version, so build it on a zeroed 512 KB image (as NextGoalTests).
    private static SaveFile Hg() => new SAV4HGSS(new byte[0x80000]) { OT = "ASH", Version = GameVersion.HG, Language = (int)LanguageID.English };

    // A blank Gen 4 save ignores SetCaught until its Pokedex is started; registering a real entity starts it.
    private static void Catch(SaveFile sav, ushort species)
    {
        if (sav is SAV4 s4)
        {
            var pk = sav.BlankPKM;
            pk.Species = species;
            pk.TID16 = 1;
            s4.Dex.SetDex(pk);
        }
        else
        {
            sav.SetCaught(species, true);
        }
    }

    public static TheoryData<string, Func<SaveFile>> Games => new()
    {
        { "Red / Blue", () => new SAV1(LanguageID.English, GameVersion.RD) },
        { "Yellow", () => new SAV1(LanguageID.English, GameVersion.YW) },
        { "Gold / Silver", () => new SAV2(LanguageID.English, GameVersion.GD) },
        { "Crystal", () => new SAV2(LanguageID.English, GameVersion.C) },
        { "Ruby / Sapphire", () => new SAV3RS() },
        { "Emerald", () => new SAV3E() },
        { "FireRed / LeafGreen", () => new SAV3FRLG() },
        { "Diamond / Pearl", () => new SAV4DP() },
        { "Platinum", () => new SAV4Pt() },
        { "HeartGold / SoulSilver", Hg },
    };

    private static readonly string[] PlatinumOnly = ["Riolu", "Rotom", "Porygon"];

    private static void PutParty(SaveFile sav, int slot, ushort species, bool egg = false)
    {
        var pk = sav.BlankPKM;
        pk.Species = species;
        pk.CurrentLevel = 30;
        pk.IsEgg = egg;
        sav.SetPartySlotAtIndex(pk, slot);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void ABlankSaveTicksNothing(string game, Func<SaveFile> make)
    {
        var list = LegendaryChecklist.From(make());
        Assert.NotNull(list);
        Assert.Equal(game, list.Game);
        Assert.Equal(0, list.Done);
        Assert.True(list.Total >= 8, $"{game} has only {list.Total} entries");
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void EveryEntryCanBeTickedFromThePokedex(string game, Func<SaveFile> make)
    {
        var sav = make();
        for (ushort s = 1; s <= sav.MaxSpeciesID; s++)
        {
            Catch(sav, s);
        }

        var list = LegendaryChecklist.From(sav)!;
        Assert.Equal(list.Total, list.Done);
        Assert.All(list.Items, i => Assert.True(i.Done, $"{game}: {i.Name}"));
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void NoEntryNamesASpeciesTwiceInOneGame(string game, Func<SaveFile> make)
    {
        var list = LegendaryChecklist.From(make())!;
        var names = list.Items.SelectMany(i => i.Name.Replace(" or ", ", ").Split(", ")).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.All(names, n => Assert.False(string.IsNullOrWhiteSpace(n) || n.StartsWith("Species", StringComparison.Ordinal), $"{game}: {n}"));
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void PlacesAreShortNamesNeverDirections(string game, Func<SaveFile> make)
    {
        var banned = new[] { "north", "south", "east", "west", "left", "right", "behind", "next to", "near", ",", "(" };
        var kinds = new[] { "Legendary", "Gift", "Fossil", "Static" };
        foreach (var item in LegendaryChecklist.From(make())!.Items)
        {
            Assert.True(kinds.Contains(item.Kind), $"{game}: {item.Kind}");
            Assert.InRange(item.Place.Split(' ').Length, 1, 5);
            Assert.All(banned, b => Assert.DoesNotContain(b, item.Place, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void ARedPartyMonTicksWithoutAPokedexFlag()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD);
        PutParty(sav, 0, 150);   // Mewtwo, never registered
        var list = LegendaryChecklist.From(sav)!;
        Assert.Equal(1, list.Done);
        Assert.True(list.Items.Single(i => i.Name == "Mewtwo").Done);
        Assert.False(list.Items.Single(i => i.Name == "Snorlax").Done);
    }

    [Fact]
    public void ABoxedMonTicks()
    {
        var sav = new SAV4Pt();
        var pk = sav.BlankPKM;
        pk.Species = (ushort)Species.Heatran;
        pk.CurrentLevel = 50;
        sav.SetBoxSlotAtIndex(pk, 3, 7);
        var list = LegendaryChecklist.From(sav)!;
        Assert.True(list.Items.Single(i => i.Name == "Heatran").Done);
        Assert.Equal(1, list.Done);
    }

    [Fact]
    public void AnEggInThePartyDoesNotTick()
    {
        var sav = new SAV4Pt();
        PutParty(sav, 0, (ushort)Species.Riolu, egg: true);
        Assert.False(LegendaryChecklist.From(sav)!.Items.Single(i => i.Name == "Riolu").Done);
    }

    [Fact]
    public void AChoiceTicksWithAnyOneOfItsSpecies()
    {
        var sav = new SAV2(LanguageID.English, GameVersion.GD);
        sav.SetCaught((ushort)Species.Totodile, true);
        var starter = LegendaryChecklist.From(sav)!.Items.Single(i => i.Kind == "Gift" && i.Place == "New Bark Town");
        Assert.Equal("Chikorita, Cyndaquil or Totodile", starter.Name);
        Assert.True(starter.Done);
    }

    [Fact]
    public void TheBeastsDifferBetweenGoldAndCrystal()
    {
        var gold = LegendaryChecklist.From(new SAV2(LanguageID.English, GameVersion.GD))!;
        var crystal = LegendaryChecklist.From(new SAV2(LanguageID.English, GameVersion.C))!;
        Assert.Contains(gold.Items, i => i.Name == "Raikou, Entei or Suicune");
        Assert.Contains(crystal.Items, i => i.Name == "Raikou or Entei");
        Assert.Contains(crystal.Items, i => i is { Name: "Suicune", Place: "Tin Tower" });
        Assert.DoesNotContain(gold.Items, i => i.Name == "Suicune");
    }

    [Fact]
    public void YellowHasItsThreeGiftStartersAndRedBlueHasThePalletChoice()
    {
        var yellow = LegendaryChecklist.From(new SAV1(LanguageID.English, GameVersion.YW))!;
        var red = LegendaryChecklist.From(new SAV1(LanguageID.English, GameVersion.RD))!;
        Assert.Contains(yellow.Items, i => i is { Name: "Squirtle", Place: "Vermilion City" });
        Assert.DoesNotContain(yellow.Items, i => i.Name.Contains(" or Squirtle", StringComparison.Ordinal));
        Assert.Contains(red.Items, i => i is { Name: "Bulbasaur, Charmander or Squirtle", Place: "Pallet Town" });
    }

    [Fact]
    public void EmeraldListsBothWeatherLegendsAndRubySapphireOneOfThem()
    {
        var emerald = LegendaryChecklist.From(new SAV3E())!;
        var ruby = LegendaryChecklist.From(new SAV3RS())!;
        Assert.Contains(emerald.Items, i => i.Name == "Groudon");
        Assert.Contains(emerald.Items, i => i.Name == "Kyogre");
        Assert.Contains(ruby.Items, i => i.Name == "Groudon or Kyogre");
    }

    [Fact]
    public void OnlyPlatinumHasRioluRotomAndPorygon()
    {
        var pt = LegendaryChecklist.From(new SAV4Pt())!.Items.Select(i => i.Name).ToList();
        var dp = LegendaryChecklist.From(new SAV4DP())!.Items.Select(i => i.Name).ToList();
        Assert.All(PlatinumOnly, n => { Assert.Contains(n, pt); Assert.DoesNotContain(n, dp); });
    }

    [Fact]
    public void GamesWithNoTableGiveNothing()
    {
        Assert.Null(LegendaryChecklist.From(null));
        Assert.Null(LegendaryChecklist.From(new SAV5BW()));
        Assert.Null(LegendaryChecklist.From(new SAV7SM()));
        Assert.False(LegendaryChecklist.Covers(GameVersion.B));
        Assert.False(LegendaryChecklist.Covers(GameVersion.X));
        Assert.False(LegendaryChecklist.Covers(GameVersion.Invalid));
        Assert.True(LegendaryChecklist.Covers(GameVersion.HG));
        Assert.Equal(10, LegendaryChecklist.GameIds.Count);
    }

    private static string TempRom()
    {
        var folder = Path.Combine(Path.GetTempPath(), "legendary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "game.gb");
    }

    [Fact]
    public void ForGameWithNoSaveSaysSo()
    {
        var result = LegendaryChecklist.ForGame("Pokemon Red", GameSystem.GameBoy, TempRom());
        Assert.Null(result.List);
        Assert.Contains("no save yet", result.Message);
    }

    [Fact]
    public void ForGameOnARomHackOrThreeDsNeverGuesses()
    {
        var rom = TempRom();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3, 4, 5]);
        var hack = LegendaryChecklist.ForGame("Red Hack", GameSystem.GameBoy, rom, _ => new SAV1(), isHack: true);
        Assert.Null(hack.List);
        Assert.Contains("ROM hack", hack.Message);
        var ds = LegendaryChecklist.ForGame("Pokemon X", GameSystem.Nintendo3DS, rom);
        Assert.Null(ds.List);
        Assert.Contains("3DS", ds.Message);
    }

    [Fact]
    public void ForGameWithGarbageOrAnOtherGameExplains()
    {
        var rom = TempRom();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3, 4, 5]);
        var garbage = LegendaryChecklist.ForGame("Pokemon Red", GameSystem.GameBoy, rom);
        Assert.Null(garbage.List);
        Assert.Equal("The save could not be read.", garbage.Message);
        var other = LegendaryChecklist.ForGame("Pokemon Black", GameSystem.NintendoDS, rom, _ => new SAV5BW());
        Assert.Null(other.List);
        Assert.Contains("outside that list", other.Message);
    }

    [Fact]
    public void ForGameWithAGoodSaveGivesTheListAndNoMessage()
    {
        var rom = TempRom();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3, 4, 5]);
        var sav = Hg();
        Catch(sav, (ushort)Species.Lugia);
        var result = LegendaryChecklist.ForGame("Pokemon HeartGold", GameSystem.NintendoDS, rom, _ => sav);
        Assert.NotNull(result.List);
        Assert.Equal("", result.Message);
        Assert.Equal(1, result.List.Done);
        Assert.Equal("Whirl Islands", result.List.Items.Single(i => i.Done).Place);
    }

    private static LibraryEntry LibEntry(GameSystem system, string title, string code, int generation, bool hack = false) =>
        new(system, title, code, "USA", generation, "game.rom", "00", DateTimeOffset.UtcNow, "game.rom", IsHack: hack);

    [Fact]
    public void TheGamePageCardAppliesToOfficialGamesWithATableOnly()
    {
        Assert.True(LegendaryChecklist.AppliesTo(LibEntry(GameSystem.GameBoy, "Pokemon Red Version", "", 1)));
        Assert.True(LegendaryChecklist.AppliesTo(LibEntry(GameSystem.GameBoyColor, "Pokemon Crystal Version", "", 2)));
        Assert.True(LegendaryChecklist.AppliesTo(LibEntry(GameSystem.GameBoyAdvance, "Pokemon Emerald Version", "BPEE", 3)));
        Assert.True(LegendaryChecklist.AppliesTo(LibEntry(GameSystem.NintendoDS, "Pokemon HeartGold Version", "IPKE", 4)));
        Assert.False(LegendaryChecklist.AppliesTo(LibEntry(GameSystem.GameBoyColor, "Pokemon Crystal Version", "", 2, hack: true)));
        Assert.False(LegendaryChecklist.AppliesTo(LibEntry(GameSystem.NintendoDS, "Pokemon Black Version", "IRBO", 5)));
        Assert.False(LegendaryChecklist.AppliesTo(LibEntry(GameSystem.Nintendo3DS, "Pokemon X", "EKJA", 6)));
        Assert.True(FeatureCatalogue.GamePageHas("legendary-checklist", LibEntry(GameSystem.GameBoy, "Pokemon Red Version", "", 1)));
        Assert.False(FeatureCatalogue.GamePageHas("legendary-checklist", LibEntry(GameSystem.NintendoDS, "Pokemon Black Version", "IRBO", 5)));
    }

    [Fact]
    public void TheChecklistSwitchIsOffByDefaultAndNeverOnForClassic()
    {
        Assert.True((new AppPrefs { LegendaryChecklist = true, Style = PlayStyle.Classic }).LegendaryChecklistOn); // V200-6: always on
        Assert.True((new AppPrefs { LegendaryChecklist = true, Style = PlayStyle.Comfortable }).LegendaryChecklistOn);
        Assert.False(AppPrefs.For(PlayStyle.Comfortable, "1.7.0").LegendaryChecklist);
    }
}
