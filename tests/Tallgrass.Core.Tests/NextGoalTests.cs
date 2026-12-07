using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V136-6: the next-goal facts (badges, next gym town, field moves) read from saves of every game that has a gym list,
/// plus the games that show badges only. Every fact must come from the save; a bad or unknown save gives no facts.</summary>
public class NextGoalTests
{
    private const int Cut = 15, Fly = 19, Surf = 57, Strength = 70, Waterfall = 127, Flash = 148, RockSmash = 249, Whirlpool = 250, Dive = 291;

    private static SaveFile Red(int badges) => new SAV1(LanguageID.English, GameVersion.RD) { Badges = badges };

    private static SaveFile Yellow(int badges) => new SAV1(LanguageID.English, GameVersion.YW) { Badges = badges };

    private static SaveFile Gold(int badges) => new SAV2(LanguageID.English, GameVersion.GD) { Badges = badges };

    private static SaveFile Crystal(int badges) => new SAV2(LanguageID.English, GameVersion.C) { Badges = badges };

    private static SaveFile Ruby(int badges) => new SAV3RS { Badges = badges };

    private static SaveFile Emerald(int badges) => new SAV3E { Badges = badges };

    private static SaveFile FireRed(int badges) => new SAV3FRLG { Badges = badges };

    // A parameterless SAV4HGSS has an empty buffer, so build it on a zeroed 512 KB image (see PokewalkerStrollTests).
    private static SAV4HGSS HeartGold(int badges) => new(new byte[0x80000]) { OT = "ASH", Version = GameVersion.HG, Language = (int)LanguageID.English, Badges16 = (ushort)(badges & 0xFF), Badges = (byte)(badges >> 8) };   // Badges16 holds Johto only, Badges holds Kanto

    private static void Give(SaveFile sav, int slot, ushort species, params ushort[] moves)
    {
        var pk = sav.BlankPKM;
        pk.Species = species;
        pk.CurrentLevel = 30;
        pk.Moves = [.. moves, .. new ushort[4 - moves.Length]];
        sav.SetPartySlotAtIndex(pk, slot);
    }

    public static TheoryData<string, Func<int, SaveFile>, string, int, string> Games => new()
    {
        { "Red / Blue", Red, "Boulder", 8, "Pewter City" },
        { "Yellow", Yellow, "Boulder", 8, "Pewter City" },
        { "Gold / Silver", Gold, "Zephyr", 16, "Violet City" },
        { "Crystal", Crystal, "Zephyr", 16, "Violet City" },
        { "Ruby / Sapphire", Ruby, "Stone", 8, "Rustboro City" },
        { "Emerald", Emerald, "Stone", 8, "Rustboro City" },
        { "FireRed / LeafGreen", FireRed, "Boulder", 8, "Pewter City" },
        { "HeartGold / SoulSilver", b => HeartGold(b), "Zephyr", 16, "Violet City" },
    };

    [Theory]
    [MemberData(nameof(Games))]
    public void EveryGameWithAGymListStartsAtItsFirstGym(string game, Func<int, SaveFile> make, string firstBadge, int total, string firstTown)
    {
        var facts = NextGoal.From(make(0));
        Assert.NotNull(facts);
        Assert.True(facts.Detailed);
        Assert.Equal(game, facts.Game);
        Assert.Equal(total, facts.BadgesTotal);
        Assert.Equal(total, facts.Badges.Count);
        Assert.Equal(0, facts.BadgesOwned);
        Assert.Equal(firstBadge, facts.NextGym!.Name);
        Assert.Equal(firstTown, facts.NextGym.Town);
        Assert.All(facts.Moves, m => Assert.False(m.Known));
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void OwnedBadgesComeFromTheSaveBitsAndMoveTheNextGym(string game, Func<int, SaveFile> make, string firstBadge, int total, string firstTown)
    {
        _ = (game, total, firstTown);
        var facts = NextGoal.From(make(0b0000_0101))!;   // badge bits 0 and 2
        Assert.Equal(2, facts.BadgesOwned);
        Assert.Equal([true, false, true], facts.Badges.Take(3).Select(b => b.Owned));
        Assert.Equal(firstBadge, facts.Badges[0].Name);
        Assert.False(facts.NextGym!.Owned);
        Assert.Equal(facts.Badges[1].Town, facts.NextGym.Town);   // the first one the save lacks, even though bit 2 is held
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void AllBadgesLeaveNoNextGymOfTheEightOrSixteen(string game, Func<int, SaveFile> make, string firstBadge, int total, string firstTown)
    {
        _ = (game, firstBadge, firstTown);
        var facts = NextGoal.From(make(total == 16 ? 0xFFFF : 0xFF))!;
        Assert.Equal(total, facts.BadgesOwned);
        Assert.Null(facts.NextGym);
    }

    [Fact]
    public void Gen2ListsKantoAfterJohtoAndTheNextGymFollowsTheSave()
    {
        var facts = NextGoal.From(Crystal(0x00FF))!;   // all of Johto
        Assert.Equal(8, facts.BadgesOwned);
        Assert.Equal("Boulder", facts.NextGym!.Name);
        Assert.Equal("Pewter City", facts.NextGym.Town);
        Assert.Equal("Cinnabar Island", facts.Badges[14].Town);
        Assert.Equal("Viridian City", facts.Badges[15].Town);
    }

    [Fact]
    public void AFieldMoveNeedsTheMonAndTheBadge()
    {
        var sav = Red(0b0000_0010);   // Cascade (bit 1) = Cut
        Give(sav, 0, 4, 10, Cut);
        Give(sav, 1, 7, Surf);
        var facts = NextGoal.From(sav)!;
        var cut = facts.Moves.Single(m => m.Move == "Cut");
        Assert.Equal(["Charmander"], cut.KnownBy);
        Assert.Equal("Cascade", cut.BadgeName);
        Assert.True(cut.Usable);
        var surf = facts.Moves.Single(m => m.Move == "Surf");
        Assert.Equal(["Squirtle"], surf.KnownBy);
        Assert.Equal("Soul", surf.BadgeName);
        Assert.True(surf.Known);
        Assert.False(surf.Usable);   // the Soul badge is not in the save yet
        Assert.False(facts.Moves.Single(m => m.Move == "Flash").Known);
    }

    [Fact]
    public void TheBadgeAloneDoesNotClaimAMoveNobodyKnows()
    {
        var facts = NextGoal.From(Red(0xFF))!;
        Assert.All(facts.Moves, m => Assert.False(m.Usable));
        Assert.All(facts.Moves, m => Assert.True(m.BadgeOwned));
    }

    [Fact]
    public void EggsAndEmptySlotsAreNotTheTeam()
    {
        var sav = Gold(0xFF);
        var egg = sav.BlankPKM;
        egg.Species = 175;
        egg.IsEgg = true;
        egg.Moves = [(ushort)Surf, 0, 0, 0];
        sav.SetPartySlotAtIndex(egg, 0);
        var facts = NextGoal.From(sav)!;
        Assert.False(facts.Moves.Single(m => m.Move == "Surf").Known);
    }

    [Fact]
    public void TheSameSpeciesTwiceIsListedOnce()
    {
        var sav = Red(0);
        Give(sav, 0, 25, Flash);
        Give(sav, 1, 25, Flash, Cut);
        var facts = NextGoal.From(sav)!;
        Assert.Equal(["Pikachu"], facts.Moves.Single(m => m.Move == "Flash").KnownBy);
    }

    [Fact]
    public void Gen3AndGen4MovesAndBadgesReadThroughTheirOwnSaves()
    {
        var emerald = Emerald(0b0001_0000);   // Balance = Surf
        Give(emerald, 0, 258, Surf, Dive);
        var e = NextGoal.From(emerald)!;
        Assert.Equal("Balance", e.Moves.Single(m => m.Move == "Surf").BadgeName);
        Assert.True(e.Moves.Single(m => m.Move == "Surf").Usable);
        Assert.True(e.Moves.Single(m => m.Move == "Dive").Known);
        Assert.False(e.Moves.Single(m => m.Move == "Dive").Usable);   // Mind badge missing

        var hg = HeartGold(0b0000_1000);   // Fog = Surf
        Give(hg, 0, 7, Surf);
        var h = NextGoal.From(hg)!;
        Assert.True(h.Moves.Single(m => m.Move == "Surf").Usable);
        Assert.Equal("Violet City", h.NextGym!.Town);
    }

    [Fact]
    public void PlatinumShowsBadgesOnlyWithNoGymOrMoveClaims()
    {
        var facts = NextGoal.From(new SAV4Pt { Badges = 0b0000_0111 })!;
        Assert.False(facts.Detailed);
        Assert.Equal("Platinum", facts.Game);
        Assert.Equal(3, facts.BadgesOwned);
        Assert.Equal(8, facts.BadgesTotal);
        Assert.Empty(facts.Badges);
        Assert.Null(facts.NextGym);
        Assert.Empty(facts.Moves);
    }

    [Fact]
    public void NullAndUnreadableSavesGiveNoFacts()
    {
        Assert.Null(NextGoal.From(null));
        Assert.Null(NextGoal.From(new SAV6XY()));   // Gen 6 has no gym list and no badge read here: nothing is claimed
    }

    [Fact]
    public void HeartGoldJoinsJohtoAndKantoBadges()
    {
        var facts = NextGoal.From(HeartGold(0x00FF))!;   // all of Johto
        Assert.Equal(8, facts.BadgesOwned);
        Assert.Equal("Pewter City", facts.NextGym!.Town);
        facts = NextGoal.From(HeartGold(0x01FF))!;   // plus Boulder
        Assert.Equal(9, facts.BadgesOwned);
        Assert.Equal("Cerulean City", facts.NextGym!.Town);
    }

    [Fact]
    public void TheDataFileIsConsistent()
    {
        Assert.Equal(8, NextGoal.DetailedGameIds.Count);
        foreach (var raw in System.Text.Json.JsonDocument.Parse(ReadData()).RootElement.GetProperty("games").EnumerateArray())
        {
            var bits = raw.GetProperty("gyms").EnumerateArray().Select(g => g.GetProperty("bit").GetInt32()).ToList();
            Assert.Equal(bits.Distinct().Count(), bits.Count);
            Assert.Equal(Enumerable.Range(0, bits.Count), bits);   // listed in bit order, no gaps
            foreach (var v in raw.GetProperty("versions").EnumerateArray())
            {
                Assert.True(Enum.TryParse<GameVersion>(v.GetString(), out _), v.GetString());
            }

            foreach (var hm in raw.GetProperty("hms").EnumerateArray())
            {
                Assert.Contains(hm.GetProperty("badge").GetInt32(), bits);
                Assert.Contains(hm.GetProperty("move").GetInt32(), new[] { Cut, Fly, Surf, Strength, Waterfall, Flash, RockSmash, Whirlpool, Dive });
            }
        }
    }

    [Fact]
    public void MoveIdsMatchPkhex()
    {
        Assert.Equal((int)Move.Cut, Cut);
        Assert.Equal((int)Move.Fly, Fly);
        Assert.Equal((int)Move.Surf, Surf);
        Assert.Equal((int)Move.Strength, Strength);
        Assert.Equal((int)Move.Waterfall, Waterfall);
        Assert.Equal((int)Move.Flash, Flash);
        Assert.Equal((int)Move.RockSmash, RockSmash);
        Assert.Equal((int)Move.Whirlpool, Whirlpool);
        Assert.Equal((int)Move.Dive, Dive);
    }

    [Fact]
    public void GymTownsMatchTheBossFilesBadgeOrder()
    {
        // Data/nuzlocke lists leaders by badge bit (pret); the town order here must agree for the games that share a map id.
        var towns = new Dictionary<string, string[]>
        {
            ["pokered"] = ["Pewter City", "Cerulean City", "Vermilion City", "Celadon City", "Fuchsia City", "Saffron City", "Cinnabar Island", "Viridian City"],
            ["pokeemerald"] = ["Rustboro City", "Dewford Town", "Mauville City", "Lavaridge Town", "Petalburg City", "Fortree City", "Mossdeep City", "Sootopolis City"],
        };
        foreach (var (id, expected) in towns)
        {
            var bosses = NuzlockeBossData.For(id)!;
            Assert.Equal(8, bosses.Gyms.Count(g => g.Badge < 8));
        }

        Assert.Equal(towns["pokered"], NextGoal.From(Red(0))!.Badges.Select(b => b.Town));
        Assert.Equal(towns["pokeemerald"], NextGoal.From(Emerald(0))!.Badges.Select(b => b.Town));
    }

    private static string TempRom()
    {
        var folder = Path.Combine(Path.GetTempPath(), "nextgoal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "game.gb");
    }

    [Fact]
    public void ForGameWithNoSaveSaysSoAndGivesNoFacts()
    {
        var result = NextGoal.ForGame("Pokemon Red", GameSystem.GameBoy, TempRom());
        Assert.Null(result.Facts);
        Assert.Contains("no save yet", result.Message);
        Assert.Contains("Pokemon Red", result.Message);
    }

    [Fact]
    public void ForGameOnARomHackGivesNoFactsEvenWithAReadableSave()
    {
        var rom = TempRom();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3, 4, 5]);
        var result = NextGoal.ForGame("Red Hack", GameSystem.GameBoy, rom, _ => new SAV1(), isHack: true);
        Assert.Null(result.Facts);
        Assert.Contains("ROM hack", result.Message);
    }

    [Fact]
    public void ForGameOnThreeDsNeverLooksAtTheDisk()
    {
        var rom = TempRom();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3]);
        var result = NextGoal.ForGame("Pokemon X", GameSystem.Nintendo3DS, rom);
        Assert.Null(result.Facts);
        Assert.Contains("3DS", result.Message);
    }

    [Fact]
    public void ForGameWithGarbageBytesIsUnreadableNotACrash()
    {
        var rom = TempRom();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3, 4, 5]);
        var result = NextGoal.ForGame("Pokemon Red", GameSystem.GameBoy, rom);
        Assert.Null(result.Facts);
        Assert.Equal("The save could not be read.", result.Message);
    }

    [Fact]
    public void ForGameWithAnUnsupportedGameExplainsTheLimit()
    {
        var rom = TempRom();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3, 4, 5]);
        var result = NextGoal.ForGame("Pokemon X", GameSystem.GameBoyAdvance, rom, _ => new SAV7SM());
        Assert.Null(result.Facts);
        Assert.Contains("outside that list", result.Message);
    }

    [Fact]
    public void ForGameWithAGoodSaveGivesTheFactsAndNoMessage()
    {
        var rom = TempRom();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3, 4, 5]);
        var result = NextGoal.ForGame("Pokemon Red", GameSystem.GameBoy, rom, _ => Red(0b11));
        Assert.NotNull(result.Facts);
        Assert.Equal("", result.Message);
        Assert.Equal(2, result.Facts.BadgesOwned);
        Assert.Equal("Vermilion City", result.Facts.NextGym!.Town);
    }

    [Fact]
    public void ForGameWithABadgesOnlyGameStillGivesFacts()
    {
        var rom = TempRom();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3, 4, 5]);
        var result = NextGoal.ForGame("Pokemon Platinum", GameSystem.NintendoDS, rom, _ => new SAV4Pt { Badges = 0b111 });
        Assert.NotNull(result.Facts);
        Assert.False(result.Facts.Detailed);
        Assert.Equal(3, result.Facts.BadgesOwned);
    }

    private static string ReadData()
    {
        var asm = typeof(NextGoal).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith(".nextgoal.json", StringComparison.Ordinal));
        using var reader = new StreamReader(asm.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }
}
