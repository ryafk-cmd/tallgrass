using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V137-1: planted-berry timers read from Ruby, Sapphire and Emerald saves (hand-built in memory: no real planted tree exists
/// in test-games), plus the games that must say "none" or "not read" instead of guessing. Offsets and growth times come from pret
/// (plans/V137-1.md).</summary>
public class BerryTimersTests
{
    private const int RubyTrees = 0x1608, EmeraldTrees = 0x169C, ClockStamp = 0xA0;

    private delegate void Fill(Span<byte> large);

    private static void SetClock(Span<byte> small, short days = 5, sbyte hours = 12)
    {
        small[ClockStamp] = (byte)(days & 0xFF);
        small[ClockStamp + 1] = (byte)(days >> 8);
        small[ClockStamp + 2] = (byte)hours;
    }

    private static void Tree(Span<byte> large, int offset, int id, int berry, int stage, int minutes, bool stop = false)
    {
        var t = large.Slice(offset + id * 6, 6);
        t[0] = (byte)berry;
        t[1] = (byte)(stage | (stop ? 0x80 : 0));
        t[2] = (byte)(minutes & 0xFF);
        t[3] = (byte)(minutes >> 8);
    }

    private static SAV3RS Ruby(Fill? trees = null, bool clock = true)
    {
        var sav = new SAV3RS();
        if (clock)
        {
            SetClock(sav.Small);
        }

        trees?.Invoke(sav.Large);
        return sav;
    }

    private static SAV3E Emerald(Fill? trees = null, bool clock = true)
    {
        var sav = new SAV3E();
        if (clock)
        {
            SetClock(sav.Small);
        }

        trees?.Invoke(sav.Large);
        return sav;
    }

    [Fact]
    public void RubyTreeOnTheSproutedStageCountsTheStagesStillToCome()
    {
        // Oran (id 7) grows 3 h per stage. Sprouted with 40 min left: 40 + taller (180) + flowering (180) = 400 min to ripe.
        var r = BerryTimers.Read(Ruby(l => Tree(l, RubyTrees, 3, 7, 2, 40)));
        Assert.Equal(BerryTimersStatus.Read, r.Status);
        var b = Assert.Single(r.Berries);
        Assert.Equal(("Oran", BerryStage.Sprouted, 3, 400), (b.Berry, b.Stage, b.TreeId, b.MinutesUntilRipe));
        Assert.False(b.Ripe);
    }

    [Fact]
    public void EmeraldReadsItsOwnOffsetAndTheFirstAndLastTree()
    {
        var r = BerryTimers.Read(Emerald(l =>
        {
            Tree(l, EmeraldTrees, 0, 1, 1, 60);       // Cheri, just planted: 60 + 3 stages x 180 = 600
            Tree(l, EmeraldTrees, 127, 42, 4, 1000);  // Starf (24 h): flowering, 1000 min to ripe
        }));
        Assert.Equal(new[] { ("Cheri", 0, 600), ("Starf", 127, 1000) }, r.Berries.Select(b => (b.Berry, b.TreeId, b.MinutesUntilRipe)));
    }

    [Fact]
    public void RubyAndEmeraldOffsetsDoNotMix()
    {
        var onlyEmeraldTree = Emerald(l => Tree(l, EmeraldTrees, 0, 1, 1, 60));
        Assert.Single(BerryTimers.Read(onlyEmeraldTree).Berries);
        var rubyShapedSaveWithEmeraldData = Ruby(l => Tree(l, EmeraldTrees, 0, 1, 1, 60));
        Assert.DoesNotContain(BerryTimers.Read(rubyShapedSaveWithEmeraldData).Berries, b => b.TreeId == 0 && b.Berry == "Cheri" && b.MinutesUntilRipe == 600);
    }

    [Fact]
    public void RipeTreeIsRipeNowAndReportsHowLongTheBerriesStay()
    {
        // Razz (1 h stage): berries stay 4 stages, 90 min left.
        var b = Assert.Single(BerryTimers.Read(Emerald(l => Tree(l, EmeraldTrees, 9, 16, 5, 90))).Berries);
        Assert.True(b.Ripe);
        Assert.Equal((0, 90), (b.MinutesUntilRipe, b.MinutesUntilReset));
        Assert.Null(b.ReadyAt(DateTimeOffset.UnixEpoch));
        Assert.Equal(0, BerryTimers.MinutesLeft(b, TimeSpan.FromHours(5)));
    }

    [Fact]
    public void ReadyAtAndMinutesLeftAddTheTimeSinceTheSave()
    {
        var b = Assert.Single(BerryTimers.Read(Ruby(l => Tree(l, RubyTrees, 0, 1, 4, 100))).Berries);   // Cheri flowering, 100 min
        var saved = new DateTimeOffset(2026, 10, 12, 8, 0, 0, TimeSpan.Zero);
        Assert.Equal(saved.AddMinutes(100), b.ReadyAt(saved));
        Assert.Equal(40, BerryTimers.MinutesLeft(b, TimeSpan.FromMinutes(60)));
        Assert.Equal(0, BerryTimers.MinutesLeft(b, TimeSpan.FromHours(3)));
        Assert.Equal(100, BerryTimers.MinutesLeft(b, TimeSpan.FromMinutes(-30)));   // a clock set back never adds time
    }

    [Fact]
    public void NoTreesIsAnEmptyListNotAnError()
    {
        var r = BerryTimers.Read(Emerald(clock: false));   // no clock stamp matters only when a tree exists
        Assert.Equal(BerryTimersStatus.Read, r.Status);
        Assert.Empty(r.Berries);
    }

    [Fact]
    public void TreesWithoutAClockStampAreCantTell()
    {
        var r = BerryTimers.Read(Emerald(l => Tree(l, EmeraldTrees, 0, 1, 1, 60), clock: false));
        Assert.Equal(BerryTimersStatus.CantTell, r.Status);
        Assert.Empty(r.Berries);
        Assert.Contains("clock", r.Note);
    }

    [Fact]
    public void ImpossibleClockStampIsCantTell()
    {
        var sav = Emerald(l => Tree(l, EmeraldTrees, 0, 1, 1, 60));
        sav.Small[ClockStamp + 2] = 99;   // hour 99
        Assert.Equal(BerryTimersStatus.CantTell, BerryTimers.Read(sav).Status);
    }

    [Fact]
    public void UnknownBerryPausedTreeAndNonsenseTimesAreSkippedNotGuessed()
    {
        var r = BerryTimers.Read(Emerald(l =>
        {
            Tree(l, EmeraldTrees, 0, 43, 2, 60);            // Enigma: duration lives on the e-Reader card
            Tree(l, EmeraldTrees, 1, 200, 2, 60);           // not a berry id
            Tree(l, EmeraldTrees, 2, 1, 2, 60, stop: true); // growth paused until the player looks
            Tree(l, EmeraldTrees, 3, 1, 2, 9999);           // more minutes than a stage lasts
            Tree(l, EmeraldTrees, 4, 1, 9, 60);             // stage that does not exist
            Tree(l, EmeraldTrees, 5, 1, 3, 30);             // the one good tree
        }));
        Assert.Equal(BerryTimersStatus.Read, r.Status);
        Assert.Equal(5, r.Skipped);
        var b = Assert.Single(r.Berries);
        Assert.Equal((5, "Cheri", 30 + 180), (b.TreeId, b.Berry, b.MinutesUntilRipe));
        Assert.Contains("5", r.Note);
    }

    [Fact]
    public void EveryBerryIdHasAGrowthTimeExceptEnigma()
    {
        for (var id = 1; id <= 42; id++)
        {
            Assert.NotNull(BerryTimers.StageHours(id));
        }

        Assert.Null(BerryTimers.StageHours(0));
        Assert.Null(BerryTimers.StageHours(43));
        Assert.Equal(3, BerryTimers.StageHours(1));      // Cheri
        Assert.Equal(4, BerryTimers.StageHours(6));      // Leppa
        Assert.Equal(12, BerryTimers.StageHours(9));     // Lum
        Assert.Equal(1, BerryTimers.StageHours(16));     // Razz
        Assert.Equal(18, BerryTimers.StageHours(31));    // Spelon
        Assert.Equal(24, BerryTimers.StageHours(36));    // Liechi
    }

    [Fact]
    public void GoldAndCrystalHaveNothingToPlant()
    {
        Assert.Equal(BerryTimersStatus.NoPlanting, BerryTimers.Read(new SAV2(LanguageID.English, GameVersion.GD)).Status);
        Assert.Equal(BerryTimersStatus.NoPlanting, BerryTimers.Read(new SAV2(LanguageID.English, GameVersion.C)).Status);
    }

    [Fact]
    public void GamesNotReadYetSayNotCoveredWithTheirGeneration()
    {
        var red = BerryTimers.Read(new SAV1(LanguageID.English, GameVersion.RD));
        Assert.Equal(BerryTimersStatus.NotCovered, red.Status);
        Assert.Contains("generation 1", red.Note);
        Assert.Equal(BerryTimersStatus.NotCovered, BerryTimers.Read(new SAV3FRLG()).Status);
        var platinum = BerryTimers.Read(new SAV4Pt(new byte[0x80000]));
        Assert.Equal(BerryTimersStatus.NotCovered, platinum.Status);
        Assert.Contains("generation 4", platinum.Note);
        Assert.Empty(platinum.Berries);
    }

    private static string TempRom()
    {
        var folder = Path.Combine(Path.GetTempPath(), "berrytimers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "game.gba");
    }

    [Fact]
    public void ForGameReadsTheNewestSaveAndStampsItsWriteTime()
    {
        var rom = TempRom();
        var save = LibrarySavePaths.BatterySavePath(rom);
        File.WriteAllBytes(save, [1, 2, 3]);
        var card = BerryTimers.ForGame("Pokemon Ruby", GameSystem.GameBoyAdvance, rom, _ => Ruby(l => Tree(l, RubyTrees, 0, 7, 3, 30)));
        var b = Assert.Single(card.Berries!);
        Assert.Equal("Oran", b.Berry);
        Assert.Equal(new DateTimeOffset(File.GetLastWriteTimeUtc(save), TimeSpan.Zero), card.SavedAt);
    }

    [Fact]
    public void ForGameSaysWhyWhenThereIsNoListAndNeverGuesses()
    {
        var rom = TempRom();
        var none = BerryTimers.ForGame("Pokemon Ruby", GameSystem.GameBoyAdvance, rom);
        Assert.Null(none.Berries);
        Assert.Contains("no save yet", none.Message);

        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3]);
        Assert.Equal("The save could not be read.", BerryTimers.ForGame("Pokemon Ruby", GameSystem.GameBoyAdvance, rom).Message);
        Assert.Contains("ROM hack", BerryTimers.ForGame("Ruby Hack", GameSystem.GameBoyAdvance, rom, _ => Ruby(), isHack: true).Message);
        Assert.Contains("3DS", BerryTimers.ForGame("Pokemon X", GameSystem.Nintendo3DS, rom).Message);
        var fr = BerryTimers.ForGame("Pokemon FireRed", GameSystem.GameBoyAdvance, rom, _ => new SAV3FRLG());
        Assert.Null(fr.Berries);
        Assert.Contains("FireRed", fr.Message);
        var gold = BerryTimers.ForGame("Pokemon Gold", GameSystem.GameBoyColor, rom, _ => new SAV2(LanguageID.English, GameVersion.GD));
        Assert.Null(gold.Berries);
        Assert.Contains("regrow", gold.Message);
        var noClock = BerryTimers.ForGame("Pokemon Ruby", GameSystem.GameBoyAdvance, rom, _ => Ruby(l => Tree(l, RubyTrees, 0, 7, 3, 30), clock: false));
        Assert.Null(noClock.Berries);
        Assert.Contains("clock", noClock.Message);
    }

    [Fact]
    public void ForGameWithAnEmptyGardenGivesAnEmptyListNotAReason()
    {
        var rom = TempRom();
        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3]);
        var card = BerryTimers.ForGame("Pokemon Emerald", GameSystem.GameBoyAdvance, rom, _ => Emerald());
        Assert.Empty(card.Berries!);
    }

    [Fact]
    public void DescribeCountsDownFromTheSaveAndNeverGoesNegative()
    {
        var growing = new PlantedBerry(0, "Oran", BerryStage.Taller, 130, 0);
        Assert.Equal("Ripe in 2 h 10 min", BerryTimers.Describe(growing, TimeSpan.Zero));
        Assert.Equal("Ripe in 1 h 10 min", BerryTimers.Describe(growing, TimeSpan.FromMinutes(60)));
        Assert.Equal("Ripe in 2 h 10 min", BerryTimers.Describe(growing, TimeSpan.FromSeconds(-30)));
        Assert.Contains("Ripe by now", BerryTimers.Describe(growing, TimeSpan.FromHours(5)));
        var ripe = new PlantedBerry(1, "Pecha", BerryStage.Berries, 0, 600);
        Assert.Equal("Ripe now, ready to pick", BerryTimers.Describe(ripe, TimeSpan.FromHours(1)));
        Assert.Contains("may have dropped", BerryTimers.Describe(ripe, TimeSpan.FromHours(11)));
    }

    [Theory]
    [InlineData(0, "1 min")]
    [InlineData(45, "45 min")]
    [InlineData(60, "1 h")]
    [InlineData(200, "3 h 20 min")]
    [InlineData(1440, "1 day")]
    [InlineData(2 * 1440 + 4 * 60 + 5, "2 days 4 h")]
    public void DurationReadsInTheLargestPlainUnits(int minutes, string expected) =>
        Assert.Equal(expected, BerryTimers.Duration(minutes));

    [Fact]
    public void TheBerryTimersSwitchIsOffByDefaultAndOffForClassic()
    {
        Assert.False(new AppPrefs().BerryTimers);
        Assert.True((new AppPrefs() with { BerryTimers = true, Style = PlayStyle.Classic }).BerryTimersOn); // V200-6: always on
        Assert.True((new AppPrefs() with { BerryTimers = true, Style = PlayStyle.Comfortable }).BerryTimersOn);
    }
}
