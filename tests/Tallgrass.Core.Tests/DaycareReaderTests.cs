using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V145-4a. No real save has an in-game deposit (234 scanned, plans/V145-4.md), so occupied slots are written into copies of
/// real saves in PKHeX's own slot formats and read back after Write(); the likely-egg rules are table tests.</summary>
public sealed class DaycareReaderTests
{
    private static string Repo()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? "";
    }

    private static SaveFile? Load(string relative)
    {
        var path = Path.Combine(Repo(), relative.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(path) && SaveUtil.TryGetSaveFile(File.ReadAllBytes(path), out var sav) ? sav : null;
    }

    private static SaveFile Reload(SaveFile sav)
    {
        Assert.True(SaveUtil.TryGetSaveFile(sav.Write().ToArray(), out var back));
        return back!;
    }

    private static DaycareParent P(int species, int gender) => new(species, SpeciesFinder.NameOf(species), "", gender, 5, 5);

    [Theory]
    [InlineData("artifacts/v14-1a/crystal/game.sav", 2)]
    [InlineData("artifacts/v14-1c/gold/game.sav", 2)]
    [InlineData("artifacts/v110-2/e1/game.sav", 3)]
    [InlineData("artifacts/v14-1c/firered/game-test.sav", 3)]
    [InlineData("artifacts/v14-1c/ruby/base.sav", 3)]
    [InlineData("test-games/fixtures/platinum-d1-4.sav", 4)]
    public void RealSavesShowAnEmptyDaycareWhenPresent(string relative, int generation)
    {
        var sav = Load(relative);
        if (sav is null)
            return; // artifacts/ and test-games/ are absent on a clean checkout

        var report = DaycareReader.Read(sav);

        Assert.True(report.Supported);
        Assert.Equal(generation, report.Generation);
        Assert.Empty(report.Parents);
        Assert.False(report.EggWaiting);
        Assert.Equal(0, report.EggSpecies);
    }

    [Fact]
    public void Gen1SaveIsNotSupported()
    {
        var sav = Load("artifacts/v110-3/r1/game.sav");
        if (sav is null)
            return;

        var report = DaycareReader.Read(sav);

        Assert.False(report.Supported);
        Assert.Contains("Gen 1", report.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadLibraryKeepsGen2To4GamesWithAReadableSave()
    {
        var gold = Path.Combine(Repo(), "artifacts", "v14-1c", "gold", "game.sav");
        var red = Path.Combine(Repo(), "artifacts", "v110-3", "r1", "game.sav");
        if (!File.Exists(gold) || !File.Exists(red))
            return;
        var root = Path.Combine(Path.GetTempPath(), "tg-daycare-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "g"));
        try
        {
            File.Copy(gold, Path.Combine(root, "g", "gold.sav"));
            File.Copy(red, Path.Combine(root, "g", "red.sav"));
            LibraryEntry Entry(string file, int gen) =>
                new(GameSystem.GameBoyColor, file, "", "USA", gen, Path.Combine("g", file), "sha", DateTimeOffset.UtcNow, file);

            var games = DaycareReader.ReadLibrary(root, [Entry("red.gb", 1), Entry("gold.gbc", 2), Entry("emerald.gba", 3)]);

            var (entry, report) = Assert.Single(games); // Gen 1 has no daycare; Emerald has no save
            Assert.Equal("gold.gbc", entry.Title);
            Assert.True(report.Supported);
            Assert.Equal(2, report.Generation);
            Assert.Empty(report.Parents);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Theory]
    [InlineData("artifacts/v14-1c/gold/game.sav")]
    [InlineData("artifacts/v14-1a/crystal/game.sav")]
    public void Gen2RoundTripReadsBothParentsAndLevelsGained(string relative)
    {
        var sav = Load(relative);
        if (sav is null)
            return;
        var daycare = (IDaycareStorage)sav;
        Put2(sav, daycare, 0, species: 1, level: 10, gainedLevels: 3, female: true);
        Put2(sav, daycare, 1, species: Ditto, level: 20, gainedLevels: 0, female: false);
        ((IDaycareEggState)sav).IsEggAvailable = true;

        var report = DaycareReader.Read(Reload(sav));

        Assert.Equal(2, report.Parents.Count);
        Assert.Equal(1, report.Parents[0].Species);
        Assert.Equal(10, report.Parents[0].DepositLevel);
        Assert.Equal(13, report.Parents[0].LevelNow);
        Assert.Equal(3, report.Parents[0].LevelsGained);
        Assert.Equal(Ditto, report.Parents[1].Species);
        Assert.Equal(0, report.Parents[1].LevelsGained);
        Assert.True(report.EggWaiting);
        Assert.Equal(1, report.EggSpecies); // Bulbasaur with Ditto
    }

    private const int Ditto = 132;

    private static void Put2(SaveFile sav, IDaycareStorage daycare, int slot, int species, int level, int gainedLevels, bool female)
    {
        var pk = (PK2)sav.BlankPKM;
        pk.Species = (ushort)species;
        pk.Stat_Level = (byte)level;
        pk.EXP = Experience.GetEXP((byte)(level + gainedLevels), pk.PersonalInfo.EXPGrowth);
        pk.IV_ATK = female ? 0 : 15; // Gen 2 gender comes from the Attack DV
        pk.Nickname = "TEST";
        pk.OriginalTrainerName = "AAAAAAA";
        var bytes = PokeList2.WrapSingle(pk);
        var target = daycare.GetDaycareSlot(slot).Span;
        Assert.Equal(target.Length, bytes.Length);
        bytes.CopyTo(target);
        daycare.SetDaycareOccupied(slot, true);
    }

    [Theory]
    [InlineData("artifacts/v110-2/e1/game.sav")]
    [InlineData("artifacts/v14-1c/firered/game-test.sav")]
    [InlineData("artifacts/v14-1c/ruby/base.sav")]
    [InlineData("test-games/fixtures/platinum-d1-4.sav")]
    public void Gen3And4RoundTripAddsDaycareExperience(string relative)
    {
        var sav = Load(relative);
        if (sav is null)
            return;
        var daycare = (IDaycareStorage)sav;
        var pk = sav.BlankPKM;
        pk.Species = 252; // Treecko, Medium Slow in both games
        pk.EXP = Experience.GetEXP(12, pk.PersonalInfo.EXPGrowth);
        pk.RefreshChecksum();
        pk.WriteEncryptedDataStored(daycare.GetDaycareSlot(0).Span[..sav.SIZE_STORED]);
        daycare.SetDaycareOccupied(0, true);
        ((IDaycareExperience)sav).SetDaycareEXP(0, Experience.GetEXP(15, pk.PersonalInfo.EXPGrowth) - pk.EXP);

        var report = DaycareReader.Read(Reload(sav));

        var parent = Assert.Single(report.Parents);
        Assert.Equal(252, parent.Species);
        Assert.Equal(12, parent.DepositLevel);
        Assert.Equal(15, parent.LevelNow);
        Assert.Equal(0, report.EggSpecies); // one parent, no egg
    }

    [Theory]
    [InlineData(2, 25, 1, 132, 2, 172, 0, "")] // Pikachu + Ditto -> Pichu in Gen 2
    [InlineData(3, 184, 1, 132, 2, 183, 298, "Sea Incense")] // Azumarill -> Marill, or Azurill with Sea Incense
    [InlineData(2, 184, 1, 132, 2, 183, 0, "")] // Gen 2 has no Azurill
    [InlineData(4, 143, 1, 132, 2, 143, 446, "Full Incense")] // Snorlax -> Snorlax, or Munchlax
    [InlineData(3, 143, 1, 132, 2, 143, 0, "")] // Gen 3 has no Munchlax
    [InlineData(3, 29, 1, 32, 0, 29, 32, "")] // Nidoran F + M
    [InlineData(3, 314, 1, 313, 0, 313, 314, "")] // Illumise + Volbeat
    [InlineData(4, 490, 2, 132, 2, 489, 0, "")] // Manaphy + Ditto -> Phione
    [InlineData(4, 6, 1, 149, 0, 4, 0, "")] // Charizard F + Dragonite M share Dragon -> Charmander
    [InlineData(4, 6, 0, 149, 1, 147, 0, "")] // female Dragonite -> Dratini
    public void LikelyEggFollowsTheGenerationRules(int gen, int a, int ga, int b, int gb, int egg, int alt, string item)
    {
        var (species, or, needs) = DaycareReader.LikelyEgg(gen, P(a, ga), P(b, gb));

        Assert.Equal(egg, species);
        Assert.Equal(alt, or);
        Assert.Equal(item, needs);
    }

    [Theory]
    [InlineData(3, 132, 2, 132, 2)] // two Ditto
    [InlineData(3, 1, 0, 4, 0)] // two males
    [InlineData(3, 1, 0, 25, 1)] // no shared egg group (Monster/Grass vs Field/Fairy)
    [InlineData(4, 150, 2, 132, 2)] // Mewtwo is Undiscovered
    [InlineData(3, 81, 2, 120, 2)] // two genderless without Ditto
    public void NoEggWhenThePairCannotBreed(int gen, int a, int ga, int b, int gb)
    {
        Assert.Equal((0, 0, ""), DaycareReader.LikelyEgg(gen, P(a, ga), P(b, gb)));
    }
}
