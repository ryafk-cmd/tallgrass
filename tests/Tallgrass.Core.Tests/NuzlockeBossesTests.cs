using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V14-3c1: level caps and the boss warning from the per-game boss lists (Gen 3).</summary>
public class NuzlockeBossesTests
{
    private static LivePartyMon Mon(int level, string name = "MON") => new(1, name, level, 20, 30, [33], ["Tackle"]);

    private static LiveSnapshot Snap(int badgeBits, int group, int map, params LivePartyMon[] party) =>
        new("test", party, badgeBits, int.PopCount(badgeBits), 100, group, map);

    private static NuzlockeBossData Data(string id) =>
        NuzlockeBossData.For(id) ?? throw new InvalidOperationException($"no boss data for {id}");

    [Theory]
    [InlineData("pokeemerald")]
    [InlineData("pokeruby")]
    [InlineData("pokefirered")]
    public void EachGen3GameHasEightGymsAndAFiveMemberLeague(string id)
    {
        var d = Data(id);
        Assert.Equal(Enumerable.Range(0, 8), d.Gyms.Select(g => g.Badge));
        Assert.Equal(["elite4", "elite4", "elite4", "elite4", "champion"], d.League.Select(b => b.Kind));
        Assert.All(d.Bosses, b => Assert.NotEmpty(b.Maps));
        Assert.False(string.IsNullOrWhiteSpace(d.Source));
        // levels only go up through the gyms and the league, so "next boss" caps never shrink as badges come in
        var levels = d.Gyms.Select(g => g.Level).Concat(d.League.Select(b => b.Level)).ToList();
        Assert.Equal(levels.Order(), levels);
    }

    [Fact]
    public void EmeraldWithNoBadgesCapsAtRoxanneAndWithOneBadgeAtBrawly()
    {
        var d = Data("pokeemerald");
        Assert.Equal(("Roxanne", 15), (d.Status(Snap(0, 0, 16, Mon(6)))!.Next.Name, d.Status(Snap(0, 0, 16, Mon(6)))!.Cap));
        var one = d.Status(Snap(0b1, 0, 16, Mon(6)))!;
        Assert.Equal(("Brawly", 19), (one.Next.Name, one.Cap));
    }

    [Fact]
    public void FireRedWithNoBadgesCapsAtBrockAndAllBadgesAtTheChampion()
    {
        var d = Data("pokefirered");
        Assert.Equal(14, d.Status(Snap(0, 3, 0, Mon(5)))!.Cap);
        var league = d.Status(Snap(0xFF, 3, 0, Mon(5)))!;
        Assert.Equal(63, league.Cap);
        Assert.Equal("Champion", league.Next.Name);
    }

    [Fact]
    public void TheCapFollowsTheFirstUnsetBadgeNotTheCount()
    {
        var d = Data("pokeemerald");
        // Brawly's badge (bit 1) without Roxanne's: the next boss is still Roxanne
        Assert.Equal("Roxanne", d.NextBoss(0b10)!.Name);
        // bits 0 and 2 set: Brawly is next
        Assert.Equal("Brawly", d.NextBoss(0b101)!.Name);
    }

    [Fact]
    public void NoWarningOutsideTheBossRoomEvenWhenOverTheCap()
    {
        var d = Data("pokeemerald");
        var status = d.Status(Snap(0, 0, 16, Mon(30, "SCEPTILE")))!;
        Assert.Null(status.Warning);
        Assert.Equal(15, status.Cap);
    }

    [Fact]
    public void WarnsInTheBossRoomWhileAMemberIsOverTheCap()
    {
        var d = Data("pokeemerald");
        var over = d.Status(Snap(0, 11, 3, Mon(14), Mon(18, "SCEPTILE"), Mon(16, "ZIGZAGOON")))!;
        Assert.Contains("SCEPTILE", over.Warning);
        Assert.Contains("Lv18", over.Warning);
        Assert.Contains("Roxanne", over.Warning);
        var fine = d.Status(Snap(0, 11, 3, Mon(14), Mon(15)))!;
        Assert.Null(fine.Warning);
    }

    [Fact]
    public void ARunWithoutLevelCapRulesShowsTheCapButNeverWarns()
    {
        var d = Data("pokeemerald");
        var status = d.Status(Snap(0, 11, 3, Mon(18, "SCEPTILE")), warn: false)!;
        Assert.Equal(15, status.Cap);
        Assert.Null(status.Warning);
    }

    [Fact]
    public void AGymThatIsNotTheNextBossDoesNotWarn()
    {
        var d = Data("pokeemerald");
        // standing in Brawly's gym (3:3) with no badges: Roxanne is next, Brawly's room is not the warning area
        Assert.Null(d.Status(Snap(0, 3, 3, Mon(30)))!.Warning);
    }

    [Fact]
    public void TheLeagueWarnsInAnyLeagueRoomAndOnTheWayIn()
    {
        var d = Data("pokeemerald");
        foreach (var (group, map) in new[] { (16, 10), (16, 14), (16, 1), (16, 4) })
        {
            var s = d.Status(Snap(0xFF, group, map, Mon(60, "SWAMPERT")))!;
            Assert.Equal(58, s.Cap);
            Assert.NotNull(s.Warning);
        }

        Assert.Null(d.Status(Snap(0xFF, 16, 10, Mon(58)))!.Warning);
    }

    [Fact]
    public void TheCapReachesTheTrackerAndTheBreachEvent()
    {
        var d = Data("pokeemerald");
        var tracker = new NuzlockeTracker(new NuzlockeState { GameId = "test", Rules = NuzlockeRules.Hardcore }, generation: 3, confirmReads: 1);
        tracker.Update(Snap(0, 0, 16, Mon(14, "SCEPTILE")));
        var snap = Snap(0, 0, 16, Mon(20, "SCEPTILE"));
        tracker.SetLevelCap(d.Status(snap)!.Cap);
        var events = tracker.Update(snap);
        Assert.Contains(events, e => e.Kind == NuzlockeEventKind.LevelCapBreach && e.Cap == 15);
        Assert.Equal(15, tracker.State.LevelCap);
    }

    [Fact]
    public void ThePanelShowsTheBossNextToTheCapAndTheWarning()
    {
        var d = Data("pokeemerald");
        var state = new NuzlockeState { GameId = "test", LevelCap = 15 };
        var status = d.Status(Snap(0, 11, 3, Mon(18, "SCEPTILE")))!;
        var lines = NuzlockePanelModel.Lines(state, 20, status);
        Assert.Contains(lines, l => l.Text == "Level cap: 15 (Roxanne)");
        var warn = Assert.Single(lines, l => l.Kind == NuzlockeLineKind.Warn);
        Assert.StartsWith("BOSS: SCEPTILE", warn.Text);
        Assert.All(lines, l => Assert.True(l.Text.Length <= NuzlockePanelModel.Width));
        // no boss data: the old line
        Assert.Contains(NuzlockePanelModel.Lines(state, 20), l => l.Text == "Level cap: 15");
    }

    [Fact]
    public void AGameWithoutBossDataHasNone()
    {
        Assert.Null(NuzlockeBossData.For("pokeplatinum"));
    }

    [Theory]
    [InlineData("pokered", 0, 0, "Brock", 14)]
    [InlineData("pokered", 0b111, 0, "Erika", 29)]
    [InlineData("pokered", 0xFF, 0, "Rival", 65)]
    [InlineData("pokeyellow", 0, 0, "Brock", 12)]
    [InlineData("pokeyellow", 0xFF, 0, "Rival", 65)]
    [InlineData("pokecrystal", 0, 24, "Falkner", 9)]
    [InlineData("pokegold", 0, 24, "Falkner", 9)]
    [InlineData("pokecrystal", 0b1, 24, "Bugsy", 16)]
    [InlineData("pokecrystal", 0xFF, 24, "Lance", 50)]
    [InlineData("pokecrystal", 0x1FF, 24, "Misty", 47)]
    [InlineData("pokecrystal", 0x1FFF, 24, "Sabrina", 48)]
    [InlineData("pokegold", 0xFFFF, 24, "Red", 81)]
    public void Gen1And2CapsFollowTheGamesOwnOrder(string id, int badgeBits, int group, string boss, int cap)
    {
        var status = Data(id).Status(Snap(badgeBits, group, 7, Mon(5)))!;
        Assert.Equal((boss, cap), (status.Next.Name, status.Cap));
    }

    [Theory]
    [InlineData("pokered")]
    [InlineData("pokeyellow")]
    [InlineData("pokegold")]
    [InlineData("pokecrystal")]
    public void EachGen1And2GameHasItsGymsAndALeague(string id)
    {
        var d = Data(id);
        var gyms = d.Gyms.ToList();
        Assert.Equal(id is "pokered" or "pokeyellow" ? 8 : 16, gyms.Count);
        Assert.Equal(gyms.Count, gyms.Select(g => g.Badge).Distinct().Count());
        Assert.Equal(4, d.League.Count(b => b.Kind == "elite4"));
        Assert.Single(d.League, b => b.Kind == "champion");
        Assert.All(d.Bosses, b => Assert.NotEmpty(b.Maps));
        Assert.All(d.Bosses.SelectMany(b => b.Maps).Concat(d.LeagueApproachMaps), key =>
        {
            var parts = key.Split(':');
            Assert.Equal(2, parts.Length);
            Assert.All(parts, p => Assert.True(int.TryParse(p, out _)));
            if (id is "pokered" or "pokeyellow")
            {
                Assert.Equal("0", parts[0]);
            }
        });
        Assert.False(string.IsNullOrWhiteSpace(d.Source));
    }

    [Fact]
    public void GenOneGymRoomsWarnByMapNumber()
    {
        var d = Data("pokered");
        // Pewter Gym is map 54 (0x36)
        Assert.NotNull(d.Status(Snap(0, 0, 54, Mon(20, "CHARIZARD")))!.Warning);
        Assert.Null(d.Status(Snap(0, 0, 38, Mon(20, "CHARIZARD")))!.Warning);
    }

    [Fact]
    public void RedOnMtSilverIsNotALeagueRoomWarning()
    {
        var d = Data("pokecrystal");
        var red = d.Status(Snap(0xFFFF, 3, 76, Mon(99, "MEW")))!;
        Assert.Equal("Red", red.Next.Name);
        Assert.NotNull(red.Warning);
        // the league rooms are not Red's area once the league is long behind the player
        Assert.Null(d.Status(Snap(0xFFFF, 16, 7, Mon(99, "MEW")))!.Warning);
    }

    [Fact]
    public void AHackIsReadWithItsBaseGamesListAndSaysTheCapMayDiffer()
    {
        Assert.True(NuzlockeBossData.IsHackHash(new string('A', 64)));
        Assert.False(NuzlockeBossData.IsHackHash(KnownDumps.All.First(k => k.Title.Contains("Emerald", StringComparison.Ordinal)).Sha256));
        var d = Data("pokeemerald");
        var status = d.Status(Snap(0, 0, 16, Mon(6)), warn: true, baseGame: true)!;
        Assert.True(status.BaseGame);
        var lines = NuzlockePanelModel.Lines(new NuzlockeState { GameId = "hack", LevelCap = 15 }, 20, status);
        Assert.Contains(lines, l => l.Text == "Base game cap; may differ" && l.Kind == NuzlockeLineKind.Dim);
        Assert.DoesNotContain(NuzlockePanelModel.Lines(new NuzlockeState { GameId = "x", LevelCap = 15 }, 20, d.Status(Snap(0, 0, 16, Mon(6)))), l => l.Text.Contains("Base game", StringComparison.Ordinal));
    }}
