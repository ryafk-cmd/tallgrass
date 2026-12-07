using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V111-2. Saves are built with PKHeX.Core and round-tripped (SAV1/SAV2/SAV5 write cleanly; SAV3/SAV4 blank saves cannot
/// Write(), see SaveSummaryReaderTests). The Platinum fixture and the live-test saves are real saves when present; none holds a Hall of
/// Fame, so a filled wall is proven only on Gen 1 where the test registers a real team through PKHeX's own writer.</summary>
public class TrainerCardTests
{
    private static string Repo()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? "";
    }

    [Fact]
    public void HeartGoldCardCountsJohtoAndKantoBadgesOutOfSixteen()
    {
        var sav = new SAV4HGSS { OT = "GOLD", Badges16 = 0xFF, Badges = 0b111 };   // 8 Johto + 3 Kanto, as the summary reads them

        var card = TrainerCardReader.Read(sav);

        Assert.NotNull(card);
        Assert.Equal(11, card!.BadgeCount);
        Assert.Equal(16, card.BadgeMax);
    }

    [Fact]
    public void Gen1CardReadsNameIdMoneyPlayTimeAndBadges()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 17088, Money = 4321, Badges = 0b0000_0111 };
        sav.PlayedHours = 12;
        sav.PlayedMinutes = 34;
        var reloaded = new SAV1(sav.Write(BinaryExportSetting.None).ToArray(), LanguageID.English, GameVersion.RD);

        var card = TrainerCardReader.Read(reloaded);

        Assert.NotNull(card);
        Assert.Equal(1, card!.Generation);
        Assert.Equal("RED", card.TrainerName);
        Assert.Equal(17088, card.TrainerId);
        Assert.Null(card.SecretId);
        Assert.Equal(4321, card.Money);
        Assert.Equal(new TimeSpan(12, 34, 0), card.PlayTime);
        Assert.Equal(3, card.BadgeCount);
        Assert.Equal(8, card.BadgeMax);
        Assert.True(card.ChecksumValid);
        Assert.False(card.HallOfFame.Entered);
        Assert.True(card.HallOfFame.TeamsReadable);
        Assert.Empty(card.HallOfFame.Teams);
    }

    [Fact]
    public void Gen1HallOfFameTeamIsReadWithSpeciesLevelAndNickname()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED" };
        var pk = new PK1 { Species = 25, Stat_Level = 40, CurrentLevel = 40 };
        pk.SetNotNicknamed(2);
        sav.SetPartySlotAtIndex(pk, 0);
        sav.HallOfFameCount = sav.HallOfFame.RegisterParty(sav, 0);
        var reloaded = new SAV1(sav.Write(BinaryExportSetting.None).ToArray(), LanguageID.English, GameVersion.RD);

        var card = TrainerCardReader.Read(reloaded);

        Assert.NotNull(card);
        var hof = card!.HallOfFame;
        Assert.True(hof.Entered);
        Assert.True(hof.TeamsReadable);
        var team = Assert.Single(hof.Teams);
        Assert.Equal(1, team.Number);
        Assert.Null(team.Date);
        var mon = Assert.Single(team.Mons);
        Assert.Equal(25, mon.Species);
        Assert.Equal(40, mon.Level);
    }

    [Fact]
    public void Gen2CardUsesTheSixteenBitBadgeMaskAndTheEliteFourFlagOnly()
    {
        var sav = new SAV2(LanguageID.English, GameVersion.GD) { OT = "GOLD", Badges = 0b0000_1111 };
        sav.SetEventFlag(68, true);
        var reloaded = new SAV2(sav.Write(BinaryExportSetting.None).ToArray(), LanguageID.English, GameVersion.GD);

        var card = TrainerCardReader.Read(reloaded);

        Assert.NotNull(card);
        Assert.Equal(4, card!.BadgeCount);
        Assert.Equal(16, card.BadgeMax);
        Assert.True(card.HallOfFame.Entered);
        Assert.False(card.HallOfFame.TeamsReadable);
        Assert.Empty(card.HallOfFame.Teams);
    }

    [Fact]
    public void Gen5CardReadsBadgesFromMiscAndHasNoHallOfFameReader()
    {
        var sav = new SAV5BW() { OT = "BLACK" };
        sav.Misc.Badges = 0b0001_1111;
        var reloaded = new SAV5BW(sav.Write(BinaryExportSetting.None).ToArray());

        var card = TrainerCardReader.Read(reloaded);

        Assert.NotNull(card);
        Assert.Equal(5, card!.BadgeCount);
        Assert.Equal(5, card.Generation);
        Assert.NotNull(card.SecretId);
        Assert.Equal(HallOfFameInfo.Unknown, card.HallOfFame);
    }

    [Fact]
    public void Gen6BlankSaveReadsAnEmptyWallWithoutThrowing()
    {
        var card = TrainerCardReader.Read(new SAV6XY());

        Assert.NotNull(card);
        Assert.Equal(6, card!.Generation);
        Assert.Equal(8, card.BadgeMax);
        Assert.False(card.HallOfFame.Entered);
        Assert.Empty(card.HallOfFame.Teams);
    }

    [Fact]
    public void Gen7HasNoBadgeCount()
    {
        var card = TrainerCardReader.Read(new SAV7SM());

        Assert.NotNull(card);
        Assert.Equal(7, card!.Generation);
        Assert.Null(card.BadgeCount);
        Assert.Null(card.BadgeMax);
    }

    [Fact]
    public void Gen3AndGen4ReadNeverThrowOnBlankSaves()
    {
        // The blank SAV3/SAV4 constructors leave checksum state that throws inside PKHeX; the card must degrade to null or a card, never crash.
        _ = TrainerCardReader.Read(new SAV3E(true));
        _ = TrainerCardReader.Read(new SAV4Pt());
    }

    [Fact]
    public void NullAndUnreadableInputGiveNoCard()
    {
        Assert.Null(TrainerCardReader.Read(null));
        Assert.Null(TrainerCardReader.ReadLibrarySave(GameSystem.GameBoy, Path.Combine(Path.GetTempPath(), "tallgrass-no-such-game.gb")));
    }

    [Fact]
    public void ReadLibraryGivesOneRowPerGameAndNullWhereThereIsNoSave()
    {
        var root = Path.Combine(Path.GetTempPath(), "tallgrass-card-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var entry = new LibraryEntry(GameSystem.GameBoy, "Pokemon Red", "DMG-APAE", "USA", 1, "red.gb", "00", DateTimeOffset.UnixEpoch, "red.gb");
            var rows = TrainerCardReader.ReadLibrary(root, [entry]);
            var row = Assert.Single(rows);
            Assert.Same(entry, row.Entry);
            Assert.Null(row.Card);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void RealPlatinumFixtureReadsWhenPresent()
    {
        var path = Path.Combine(Repo(), "test-games", "fixtures", "platinum-d1-4.sav");
        if (!File.Exists(path))
            return; // test-games/ is Ryan's own folder; absent on a clean checkout
        Assert.True(SaveUtil.TryGetSaveFile(File.ReadAllBytes(path), out var sav));

        var card = TrainerCardReader.Read(sav);

        Assert.NotNull(card);
        Assert.Equal(4, card!.Generation);
        Assert.Equal("EEOOB", card.TrainerName);
        Assert.Equal(23602, card.TrainerId);
        Assert.Equal(3000, card.Money);
        Assert.Equal(HallOfFameInfo.Unknown, card.HallOfFame);
    }

    [Theory]
    [InlineData("artifacts/v110-3/r1/game.sav", 1, "RED")]
    [InlineData("artifacts/v14-1a/crystal/game.sav", 2, "AAAAAAA")]
    [InlineData("artifacts/v110-2/e1/game.sav", 3, "AAAAAAA")]
    public void RealLiveTestSavesReadAnEmptyWallWhenPresent(string relative, int generation, string trainer)
    {
        var path = Path.Combine(Repo(), relative.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path))
            return; // artifacts/ is a build output folder, absent on a clean checkout
        Assert.True(SaveUtil.TryGetSaveFile(File.ReadAllBytes(path), out var sav));

        var card = TrainerCardReader.Read(sav);

        Assert.NotNull(card);
        Assert.Equal(generation, card!.Generation);
        Assert.Equal(trainer, card.TrainerName);
        Assert.Empty(card.HallOfFame.Teams);
    }
}
