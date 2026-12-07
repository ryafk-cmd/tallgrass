using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V148-3: Battle Frontier streaks and symbols read from an in-memory Emerald save (no real Frontier save exists in
/// test-games; offsets verified against pret and PKHeX in plans/V148-3.md), plus the cases that must say why there is nothing to show.</summary>
public class BattleRecordsTests
{
    private const int SymbolSilverTower = 2244, SymbolGoldTower = 2245, FlagsOffset = 0x1270;

    private static SAV3E WithTowerBest(int best, int current = 0)
    {
        var sav = new SAV3E();
        var frontier = sav.SmallBlock.BattleFrontier;
        frontier.SetStat(BattleFrontierFacility3.Tower, BattleFrontierBattleMode3.Singles, BattleFrontierRecordType3.Level50, BattleFrontierStatType3.RecordStreak, (ushort)best);
        if (current > 0)
        {
            frontier.SetStat(BattleFrontierFacility3.Tower, BattleFrontierBattleMode3.Singles, BattleFrontierRecordType3.Level50, BattleFrontierStatType3.CurrentStreak, (ushort)current);
        }

        return sav;
    }

    [Fact]
    public void TowerBestStreakIsReadAsOneLine()
    {
        var (lines, _, _) = BattleRecords.Read(WithTowerBest(21, 3));
        var line = Assert.Single(lines);
        Assert.Equal(new BattleRecordLine("Battle Tower", "Singles", "Level 50", 21, 3), line);
        Assert.Equal("Battle Tower · Singles · Level 50: best 21, now 3", BattleRecords.Describe(line));
    }

    [Fact]
    public void LineWithoutACurrentStreakOmitsNow()
    {
        var (lines, _, _) = BattleRecords.Read(WithTowerBest(7));
        Assert.Equal("Battle Tower · Singles · Level 50: best 7", BattleRecords.Describe(Assert.Single(lines)));
    }

    [Fact]
    public void BlankSaveHasNoLinesSymbolsOrPass()
    {
        var (lines, symbols, pass) = BattleRecords.Read(new SAV3E());
        Assert.Empty(lines);
        Assert.Empty(symbols);
        Assert.False(pass);
    }

    [Fact]
    public void SymbolFlagsAreReadFromTheSystemFlagBits()
    {
        var sav = new SAV3E();
        sav.SetEventFlag(SymbolSilverTower, true);
        Assert.NotEqual(0, sav.Large[FlagsOffset + SymbolSilverTower / 8] & (1 << (SymbolSilverTower % 8)));
        var (_, symbols, _) = BattleRecords.Read(sav);
        var s = Assert.Single(symbols);
        Assert.Equal(new BattleSymbols("Battle Tower", true, false), s);
        Assert.Equal("Battle Tower: Silver symbol", BattleRecords.Describe(s));

        sav.SetEventFlag(SymbolGoldTower, true);
        var both = Assert.Single(BattleRecords.Read(sav).Symbols);
        Assert.Equal("Battle Tower: Silver and Gold symbols", BattleRecords.Describe(both));
    }

    [Fact]
    public void ReadLeavesTheSaveBytesUnchanged()
    {
        var sav = WithTowerBest(21, 3);
        sav.SetEventFlag(SymbolGoldTower, true);
        var small = sav.Small.ToArray();
        var large = sav.Large.ToArray();
        BattleRecords.Read(sav);
        Assert.Equal(small, sav.Small.ToArray());
        Assert.Equal(large, sav.Large.ToArray());
    }

    [Fact]
    public void SingleModeFacilitiesNameNoMode()
    {
        var sav = new SAV3E();
        sav.SmallBlock.BattleFrontier.SetStat(BattleFrontierFacility3.Arena, BattleFrontierBattleMode3.Singles, BattleFrontierRecordType3.OpenLevel, BattleFrontierStatType3.RecordStreak, 9);
        var line = Assert.Single(BattleRecords.Read(sav).Lines);
        Assert.Equal("Battle Arena · Open level: best 9", BattleRecords.Describe(line));
    }

    [Fact]
    public void ForGameWithoutASaveSaysSo()
    {
        var card = BattleRecords.ForGame("Pokemon Emerald", Path.Combine(Path.GetTempPath(), "tg-v148-3-none", "emerald.gba"));
        Assert.Null(card.Lines);
        Assert.Contains("no save yet", card.Message);
    }

    [Fact]
    public void ForGameReadsTheNewestSaveAndRejectsOtherGames()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tg-v148-3-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var rom = Path.Combine(dir, "emerald.gba");
            var savePath = LibrarySavePaths.BatterySavePath(rom);
            File.WriteAllBytes(savePath, [1, 2, 3]);

            var emerald = WithTowerBest(21);
            var ok = BattleRecords.ForGame("Pokemon Emerald", rom, _ => emerald);
            Assert.Equal(21, Assert.Single(ok.Lines!).Best);

            var other = BattleRecords.ForGame("Pokemon Ruby", rom, _ => new SAV3RS());
            Assert.Null(other.Lines);
            Assert.Contains("not an Emerald or Platinum save", other.Message);

            var unreadable = BattleRecords.ForGame("Pokemon Emerald", rom, _ => null);
            Assert.Null(unreadable.Lines);
            Assert.Contains("could not be read", unreadable.Message);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    // V149-5: Platinum. Stat i is a u16 at General 0x68D8 + 2 * i (plans/V149-5.md); no played Frontier save exists, so values are written in memory.
    private static void SetStat(SAV4Pt sav, int index, int value) =>
        BitConverter.GetBytes((ushort)value).CopyTo(sav.General.Slice(0x68D8 + 2 * index, 2));

    private static string Repo()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? "";
    }

    [Fact]
    public void PlatinumStreaksAreReadFromTheFrontierStatBlock()
    {
        var sav = new SAV4Pt();
        SetStat(sav, 0, 35);   // Tower record, singles
        SetStat(sav, 1, 12);   // Tower latest, singles
        SetStat(sav, 4, 7);    // Tower record, multi
        SetStat(sav, 18, 9);   // Factory group 2 (level 50 doubles) record
        SetStat(sav, 23, 4);   // Factory group 3 (open doubles) latest only
        SetStat(sav, 78, 21);  // Castle doubles record
        SetStat(sav, 98, 15);  // Arcade multi record
        var lines = BattleRecords.Read(sav);
        Assert.Equal(6, lines.Count);
        Assert.Contains(new BattleRecordLine("Battle Tower", "Singles", "", 35, 12, "last"), lines);
        Assert.Contains(new BattleRecordLine("Battle Tower", "Multi", "", 7, 0, "last"), lines);
        Assert.Contains(new BattleRecordLine("Battle Factory", "Doubles", "Level 50", 9, 0, "last"), lines);
        Assert.Contains(new BattleRecordLine("Battle Factory", "Doubles", "Open level", 0, 4, "last"), lines);
        Assert.Contains(new BattleRecordLine("Battle Castle", "Doubles", "", 21, 0, "last"), lines);
        Assert.Contains(new BattleRecordLine("Battle Arcade", "Multi", "", 15, 0, "last"), lines);
        Assert.Equal("Battle Tower · Singles: best 35, last 12", BattleRecords.Describe(lines[0]));
    }

    [Fact]
    public void BlankPlatinumSaveHasNoLines() => Assert.Empty(BattleRecords.Read(new SAV4Pt()));

    [Fact]
    public void RealPlatinumFixtureHasNoFrontierPlay()
    {
        var path = Path.Combine(Repo(), "test-games", "fixtures", "platinum-d1-4.sav");
        if (!File.Exists(path))
        {
            return; // test-games/ is absent on a clean checkout
        }

        Assert.True(SaveUtil.TryGetSaveFile(File.ReadAllBytes(path), out var sav));
        Assert.Empty(BattleRecords.Read(Assert.IsType<SAV4Pt>(sav)));
    }

    [Fact]
    public void ForGameReadsAPlatinumSave()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tg-v149-5-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var rom = Path.Combine(dir, "platinum.nds");
            File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3]);
            var sav = new SAV4Pt();
            SetStat(sav, 0, 40);
            var card = BattleRecords.ForGame("Pokemon Platinum", rom, _ => sav);
            Assert.Equal(40, Assert.Single(card.Lines!).Best);
            Assert.Empty(card.Symbols);
            Assert.False(card.HasPass);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
