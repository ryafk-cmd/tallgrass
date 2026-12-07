using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V19-4: the battle helper's type chart, damage estimate, move table, panel text, pause menu row, saved setting and catalogue entry.</summary>
public class BattleHelperTests : IDisposable
{
    private const int Normal = 0, Poison = 3, Ground = 4, Rock = 5, Bug = 6, Ghost = 7, Steel = 8, Fire = 9, Water = 10, Grass = 11, Electric = 12, Psychic = 13, Ice = 14, Flying = 2;

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-battle-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Theory]
    [InlineData(3, Water, Fire, Fire, 2)]
    [InlineData(3, Electric, Ground, Ground, 0)]
    [InlineData(3, Fire, Bug, Steel, 4)]
    [InlineData(3, Rock, Fire, Flying, 4)]
    [InlineData(3, Grass, Water, Ground, 4)]
    [InlineData(3, Normal, Rock, Rock, 0.5)]
    [InlineData(3, Fire, Water, Rock, 0.25)]
    [InlineData(3, Normal, Ghost, Ghost, 0)]
    [InlineData(3, Ice, Fire, Fire, 0.5)]
    [InlineData(1, Ice, Fire, Fire, 1)]
    [InlineData(1, Ghost, Psychic, Psychic, 0)]
    [InlineData(2, Ghost, Psychic, Psychic, 2)]
    [InlineData(1, Bug, Poison, Poison, 2)]
    [InlineData(2, Bug, Poison, Poison, 0.5)]
    [InlineData(1, Poison, Bug, Bug, 2)]
    [InlineData(2, Poison, Bug, Bug, 1)]
    public void TypeChartMatchesTheGeneration(int generation, int attack, int defend1, int defend2, double expected) =>
        Assert.Equal(expected, BattleHelper.Effectiveness(generation, attack, defend1, defend2));

    [Fact]
    public void DamageUsesTheGenerationFormula()
    {
        Assert.Equal((93, 110), BattleHelper.Damage(3, 50, 80, 100, 100, stab: true, 2));
        Assert.Equal((0, 0), BattleHelper.Damage(3, 50, 80, 100, 100, stab: true, 0));
        Assert.Equal((0, 0), BattleHelper.Damage(3, 50, 0, 100, 100, stab: false, 1));
        var (min, max) = BattleHelper.Damage(1, 50, 80, 100, 100, stab: false, 1);
        Assert.True(min < max && min > 0);
        Assert.Equal((1, 1), BattleHelper.Damage(3, 5, 10, 5, 400, stab: false, 0.25));
    }

    [Fact]
    public void SpeciesTypesAreConvertedToModernNumbering()
    {
        Assert.Equal((Grass, Poison), BattleHelper.SpeciesTypes(1, 1));
        Assert.Equal((Ghost, Poison), BattleHelper.SpeciesTypes(1, 94));
        Assert.Equal((Electric, Steel), BattleHelper.SpeciesTypes(2, 81));
        Assert.Equal((Water, Flying), BattleHelper.SpeciesTypes(3, 130));
        Assert.Equal((Ground, Ground), BattleHelper.SpeciesTypes(1, 50));
        Assert.Equal((0, 0), BattleHelper.SpeciesTypes(1, 200));
    }

    [Fact]
    public void EveryDamagingMoveHasAKnownType()
    {
        var count = 0;
        for (var id = 1; id <= BattleMoves.MaxMove; id++)
        {
            if (BattleMoves.Power(id, 3) <= 0)
            {
                continue;
            }

            count++;
            var type = MoveInfo.GetType((ushort)id, EntityContext.Gen3);
            Assert.InRange((int)type, 0, 16);
        }

        Assert.True(count > 150);
        Assert.Equal(0, BattleMoves.Power(0, 3));
        Assert.Equal(0, BattleMoves.Power(355, 3));
        Assert.Equal(95, BattleMoves.Power(85, 3));
        Assert.Equal(60, BattleMoves.Power(44, 1)); // V164-2: Bite is 60 in Red's own move table (plans/V164-1.md), not 20
        Assert.Equal(60, BattleMoves.Power(44, 2));
        Assert.Equal(0, BattleMoves.Power(14, 3));
    }

    [Fact]
    public void EstimatedStatsAreSensible()
    {
        var gyarados = BattleHelper.EstimateStats(3, 130, 30);
        Assert.NotNull(gyarados);
        Assert.Equal(gyarados.HpCurrent, gyarados.HpMax);
        Assert.True(gyarados.HpMax > 80 && gyarados.Atk > gyarados.SpA);
        var gen1 = BattleHelper.EstimateStats(1, 25, 20);
        Assert.NotNull(gen1);
        Assert.Equal(gen1.SpA, gen1.SpD);
        Assert.Null(BattleHelper.EstimateStats(1, 300, 20));
    }

    [Fact]
    public void Gen1DecodeFillsSpecialInBothSpecialStats()
    {
        var pk = new PK1 { Species = 25, Stat_Level = 20, Stat_HPCurrent = 40, Stat_HPMax = 50, Stat_ATK = 30, Stat_DEF = 25, Stat_SPC = 33, Stat_SPE = 40 };
        pk.Move1 = 84;
        var mon = LiveGameReader.Decode(1, pk.Data.ToArray());
        Assert.NotNull(mon.Stats);
        Assert.Equal(50, mon.Stats.HpMax);
        Assert.Equal(40, mon.Stats.HpCurrent);
        Assert.Equal(33, mon.Stats.SpA);
        Assert.Equal(33, mon.Stats.SpD);
        Assert.Equal(30, mon.Stats.Atk);
    }

    [Fact]
    public void AdviseSizesEveryMoveAgainstTheFoe()
    {
        var pikachu = new LivePartyMon(25, "PIKACHU", 30, 60, 60, [85, 33, 14], ["Thunderbolt", "Tackle", "Swords Dance"], false,
            new BattleStats(60, 60, 40, 30, 50, 40, 45));
        var gyarados = new LiveFoe(130, "GYARADOS", 30, false);
        var advice = BattleHelper.Advise(3, pikachu, gyarados);
        Assert.NotNull(advice);
        Assert.True(advice.FoeStatsEstimated);
        Assert.Equal("Water/Flying", advice.FoeTypes);
        Assert.Equal(3, advice.Moves.Count);
        var bolt = advice.Moves[0];
        Assert.Equal(4, bolt.Multiplier);
        Assert.True(bolt.Special);
        Assert.True(bolt.Damages);
        Assert.True(bolt.MaxDamage >= bolt.MinDamage && bolt.MinDamage > 0);
        Assert.True(bolt.MaxPercent > 0);
        var tackle = advice.Moves[1];
        Assert.Equal(1, tackle.Multiplier);
        Assert.False(tackle.Special);
        Assert.False(advice.Moves[2].Damages);

        var exact = new LiveFoe(130, "GYARADOS", 30, false, new BattleStats(100, 100, 60, 50, 40, 60, 81));
        Assert.False(BattleHelper.Advise(3, pikachu, exact)!.FoeStatsEstimated);
        Assert.Null(BattleHelper.Advise(3, pikachu, new LiveFoe(0, "?", 5, false)));
        Assert.Null(BattleHelper.Advise(4, pikachu, gyarados));
        Assert.Null(BattleHelper.Advise(1, pikachu, new LiveFoe(200, "?", 5, false)));
    }

    [Fact]
    public void AdviseSaysNoEffectForAnImmuneFoe()
    {
        var pikachu = new LivePartyMon(25, "PIKACHU", 30, 60, 60, [85], ["Thunderbolt"]);
        var advice = BattleHelper.Advise(3, pikachu, new LiveFoe(74, "GEODUDE", 10, false))!;
        Assert.Equal(0, advice.Moves[0].Multiplier);
        Assert.False(advice.Moves[0].Damages);
        Assert.Equal("Thunderbolt no effect", BattleHelperPanelModel.MoveLine(advice.Moves[0]));
    }

    [Fact]
    public void LeadIsTheFirstPartyMemberThatHasNotFainted()
    {
        LivePartyMon Mon(int hp) => new(25, "PIKACHU", 20, hp, 45, [84], ["Thunder Shock"]);
        var snapshot = new LiveSnapshot("test", [Mon(0), Mon(12), Mon(30)], 0, 0, 0, 0, 0);
        Assert.Equal(12, BattleHelper.Lead(snapshot)!.Hp);
        Assert.Null(BattleHelper.Lead(new LiveSnapshot("test", [Mon(0)], 0, 0, 0, 0, 0)));
        Assert.Null(BattleHelper.Lead(null));
    }

    [Fact]
    public void PanelLinesFitTheColumn()
    {
        Assert.Equal("BATTLE HELPER", BattleHelperPanelModel.Lines(null)[0]);
        var pikachu = new LivePartyMon(25, "PIKACHU", 30, 60, 60, [85, 33, 98, 84], ["Thunderbolt", "Tackle", "Quick Attack", "Thunder Shock"]);
        var lines = BattleHelperPanelModel.Lines(BattleHelper.Advise(3, pikachu, new LiveFoe(130, "GYARADOS", 30, false)));
        Assert.Equal("BATTLE HELPER", lines[0]);
        Assert.Equal("GYARADOS Lv30", lines[1]);
        Assert.Contains("Damage is an estimate", lines);
        Assert.Contains("PIKACHU moves:", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Lead ", StringComparison.Ordinal));
        Assert.All(lines, l => Assert.True(l.Length <= BattleHelperPanelModel.MaxChars, l));
        Assert.Contains(lines, l => l.StartsWith("Thunderbolt x4", StringComparison.Ordinal));
    }

    [Fact]
    public void MoveLineShowsKoRanges()
    {
        BattleMoveAdvice Move(int min, int max) => new("Surf", "Water", 95, 2, 10, 20, min, max, true);
        Assert.Equal("Surf x2 45-53%", BattleHelperPanelModel.MoveLine(Move(45, 53)));
        Assert.Equal("Surf x2 80%-KO", BattleHelperPanelModel.MoveLine(Move(80, 120)));
        Assert.Equal("Surf x2 KO", BattleHelperPanelModel.MoveLine(Move(100, 150)));
        Assert.Equal("Growl -", BattleHelperPanelModel.MoveLine(new BattleMoveAdvice("Growl", "Normal", 0, 1, 0, 0, 0, 0, false)));
    }

    [Fact]
    public void PauseMenuHasABattleHelperRowAfterThePartyPanel()
    {
        var setting = new BattleHelperSetting();
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), battle: setting);
        Assert.Contains("Battle helper: Off", menu.Labels());
        Assert.True(Array.IndexOf(menu.Labels().ToArray(), "Battle helper: Off") > Array.IndexOf(menu.Labels().ToArray(), "Party panel: Off"));
        while (menu.Selected != MenuRow.BattleHelper)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.BattleHelperChanged, menu.Handle(MenuInput.Accept));
        Assert.True(setting.On);
        Assert.Equal("Battle helper: On", menu.Labels()[menu.SelectedIndex]);
        Assert.Equal(MenuAction.BattleHelperChanged, menu.Handle(MenuInput.Left));
        Assert.False(setting.On);
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed()).Labels(), l => l.StartsWith("Battle helper", StringComparison.Ordinal));
    }

    [Fact]
    public void SettingDefaultsToOffAndIsRemembered()
    {
        var store = new PlayerSettingsStore(root);
        Assert.False(store.ReadBattleHelper());
        store.SaveBattleHelper(true);
        Assert.True(new PlayerSettingsStore(root).ReadBattleHelper());
        store.SaveBattleHelper(false);
        Assert.False(store.ReadBattleHelper());
    }

    [Fact]
    public void TheHelperIsAHelperFeatureWithASettingsAddress()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "battle-helper");
        Assert.Equal(FeatureKind.Helper, feature.Kind);
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Contains(SettingsIndex.Search("damage"), s => s.Id == "battle-helper");
        Assert.False(new BattleHelperSetting().On);
    }

    // Task V178-2 (plans/V178-1.md): Gen 1 party members with exact stats (Special in SpA and SpD), the --live-test-save team plus a few more.
    private static LivePartyMon Charmander(int hp = 33, int level = 12, string name = "CHARMANDER") =>
        new(4, name, level, hp, 33, [10, 45, 52], ["Scratch", "Growl", "Ember"], false, new BattleStats(hp, 33, 18, 16, 17, 17, 19));

    private static LivePartyMon Pidgey(int hp = 25, string name = "PIDGEY") =>
        new(16, name, 8, hp, 25, [33, 28], ["Tackle", "Sand-Attack"], false, new BattleStats(hp, 25, 13, 12, 11, 11, 15));

    private static LivePartyMon Pikachu(int hp = 19, int level = 5, bool egg = false) =>
        new(25, "PIKACHU", level, hp, 19, [33, 84], ["Tackle", "Thunder Shock"], false, new BattleStats(hp, 19, 10, 8, 10, 10, 14), Egg: egg);

    private static readonly LiveFoe WildPidgey = new(16, "PIDGEY", 3, false, new BattleStats(15, 15, 8, 8, 7, 7, 0));

    [Fact]
    public void SwitchAdvicePicksTheMemberWhoseBestMoveHitsHardest()
    {
        var growlOnly = new LivePartyMon(4, "CHARMANDER", 12, 33, 33, [45], ["Growl"], false, new BattleStats(33, 33, 18, 16, 17, 17, 19));
        var advice = BattleHelper.AdviseSwitch(1, [growlOnly, Pidgey(), Pikachu()], WildPidgey);
        Assert.NotNull(advice);
        Assert.Equal("PIKACHU", advice.Name);
        Assert.Equal("Thunder Shock", advice.Best!.Move);
        Assert.Equal(2, advice.Best.Multiplier);
        Assert.True(advice.BetterThanLead);
    }

    // Task V178-2 part 2d: the real Red battles of tools/win/v178-2-check.ps1 (artifacts/V178-2/r2 and f2 p1/p2.live.json), whose
    // play reports read "Rattata vs Charmander: no better switch-in", "Rattata vs Pidgey: no better switch-in" and
    // "Pidgey vs Pidgey: best switch-in Pikachu Thunder Shock x2 100-120%".
    [Fact]
    public void SwitchAdviceMatchesTheRealRedRoute1Battles()
    {
        LivePartyMon[] Party(int charmanderHp) =>
        [
            new(4, "Charmander", 12, charmanderHp, 31, [10, 45, 52], ["Scratch", "Growl", "Ember"], false, new BattleStats(charmanderHp, 31, 17, 15, 17, 17, 20)),
            new(16, "Pidgey", 8, 18, 24, [33, 28], ["Tackle", "Sand Attack"], false, new BattleStats(18, 24, 12, 11, 10, 10, 13)),
            new(25, "Pikachu", 5, 9, 18, [84, 45], ["Thunder Shock", "Growl"], false, new BattleStats(9, 18, 10, 8, 10, 10, 14)),
        ];
        var rattata = new LiveFoe(19, "Rattata", 3, false, new BattleStats(14, 14, 8, 7, 7, 7, 0));
        var pidgey = new LiveFoe(16, "Pidgey", 3, false, new BattleStats(15, 15, 7, 8, 7, 7, 0));

        Assert.False(BattleHelper.AdviseSwitch(1, Party(28), rattata)!.BetterThanLead);
        Assert.False(BattleHelper.AdviseSwitch(1, Party(0), rattata)!.BetterThanLead);
        var lead = BattleHelper.Advise(1, Party(0)[1], pidgey)!.Moves[0];
        Assert.Equal((53, 66), (lead.MinPercent, lead.MaxPercent));
        var swap = BattleHelper.AdviseSwitch(1, Party(0), pidgey)!;
        Assert.True(swap.BetterThanLead);
        Assert.Equal("Pikachu", swap.Name);
        Assert.Equal(("Thunder Shock", 2.0, 100, 120), (swap.Best!.Move, swap.Best.Multiplier, swap.Best.MinPercent, swap.Best.MaxPercent));
    }

    [Fact]
    public void SwitchAdviceNeverPicksTheLeadAFaintedMemberOrAnEgg()
    {
        var advice = BattleHelper.AdviseSwitch(1, [Pikachu(hp: 0, level: 40), Pidgey(), Pikachu(hp: 0, level: 40), Pikachu(level: 40, egg: true), Charmander()], WildPidgey)!;
        Assert.Equal("CHARMANDER", advice.Name);
        var strongLead = BattleHelper.AdviseSwitch(1, [Pikachu(level: 40), Pidgey()], WildPidgey)!;
        Assert.Equal("PIDGEY", strongLead.Name);
        Assert.False(strongLead.BetterThanLead);
    }

    [Fact]
    public void SwitchAdviceIsNullWhenNobodyElseCanComeIn()
    {
        Assert.Null(BattleHelper.AdviseSwitch(1, [Pikachu(), Pidgey(hp: 0)], WildPidgey));
        Assert.Null(BattleHelper.AdviseSwitch(1, [Pikachu()], WildPidgey));
        Assert.Null(BattleHelper.AdviseSwitch(1, [Pikachu(hp: 0), Pidgey(hp: 0)], WildPidgey));
        Assert.Null(BattleHelper.AdviseSwitch(1, [Pikachu(), Pidgey()], new LiveFoe(200, "?", 5, false)));
    }

    [Fact]
    public void SwitchAdviceCountsAKoAsAKo()
    {
        // Both knock the Lv3 Pidgey out many times over: the shares are capped at a KO, so the stronger Pikachu is not "better".
        var advice = BattleHelper.AdviseSwitch(1, [Charmander(level: 50), Pikachu(level: 50)], WildPidgey)!;
        Assert.Equal("PIKACHU", advice.Name);
        Assert.False(advice.BetterThanLead);
        Assert.Equal("Thunder Shock", advice.Best!.Move); // Tackle KOs too; the x2 move is the one shown
    }

    [Fact]
    public void SwitchAdviceSkipsMovesWithNoEffect()
    {
        var gastly = new LiveFoe(92, "GASTLY", 10, false, new BattleStats(30, 30, 15, 14, 30, 30, 0));
        var advice = BattleHelper.AdviseSwitch(1, [Pikachu(), Pidgey(name: "NORMAL"), Charmander()], gastly)!;
        Assert.Equal("CHARMANDER", advice.Name); // Pidgey's Tackle cannot touch a Ghost; Charmander still has Ember
        var none = BattleHelper.AdviseSwitch(1, [Pikachu(), Pidgey()], gastly)!;
        Assert.Equal("PIDGEY", none.Name);
        Assert.Null(none.Best);
        Assert.False(none.BetterThanLead);
    }

    [Fact]
    public void SwitchAdviceWeighsTypeNotJustPower()
    {
        // Body Slam (85) is resisted by a Rock type; Water Gun (40) hits Geodude x4, so it is Squirtle's best move.
        var squirtle = new LivePartyMon(7, "SQUIRTLE", 10, 29, 29, [34, 55], ["Body Slam", "Water Gun"], false, new BattleStats(29, 29, 15, 18, 15, 15, 14));
        var geodude = new LiveFoe(74, "GEODUDE", 20, false, new BattleStats(50, 50, 40, 47, 18, 18, 16));
        var advice = BattleHelper.AdviseSwitch(1, [Pikachu(), squirtle], geodude)!;
        Assert.Equal("SQUIRTLE", advice.Name);
        Assert.Equal("Water Gun", advice.Best!.Move);
        Assert.Equal(4, advice.Best.Multiplier);
    }

    [Fact]
    public void SwitchAdviceBreaksATieByPartySlot()
    {
        var advice = BattleHelper.AdviseSwitch(1, [Charmander(), Pidgey(name: "FIRST"), Pidgey(name: "SECOND")], WildPidgey)!;
        Assert.Equal("FIRST", advice.Name);
    }

    [Fact]
    public void SwitchLinesNameTheMemberAndHowHardItHits()
    {
        SwitchAdvice Swap(int min, int max, bool better = true) => new("PIKACHU", new BattleMoveAdvice("Thunder Shock", "Electric", 40, 2, 10, 12, min, max, true), better);
        Assert.Equal(["Best switch-in: PIKACHU", "Thunder Shock x2 about 45%"], BattleHelperPanelModel.SwitchLines(Swap(40, 50)));
        Assert.Equal("Thunder Shock x2 may KO", BattleHelperPanelModel.SwitchLines(Swap(80, 120))[1]);
        Assert.Equal("Thunder Shock x2 KO", BattleHelperPanelModel.SwitchLines(Swap(100, 150))[1]);
        Assert.Equal(["No better switch-in"], BattleHelperPanelModel.SwitchLines(Swap(40, 50, better: false)));
        Assert.Equal(["No better switch-in"], BattleHelperPanelModel.SwitchLines(new SwitchAdvice("PIDGEY", null, false)));
    }

    // Task V178-2 part 2c: the real panel showed "Thunder Sho x2 KO". Every Gen 1 move (1-165) keeps its whole name on the
    // longest switch line ("x1/4 about 99%"), and a name too long for the line is cut, never the numbers.
    [Fact]
    public void SwitchLinesKeepEveryGen1MoveNameWhole()
    {
        string Line(string move, double multiplier, int min, int max) =>
            BattleHelperPanelModel.SwitchLines(new SwitchAdvice("PIKACHU", new BattleMoveAdvice(move, "Normal", 40, multiplier, 1, 1, min, max, false), true))[1];
        foreach (var move in PKHeX.Core.GameInfo.Strings.Move.Skip(1).Take(165))
        {
            Assert.Equal($"{move} x1/4 about 99%", Line(move, 0.25, 99, 99));
        }

        Assert.Equal("Abcdefghijklmnopqrstuvw x2 KO", Line("Abcdefghijklmnopqrstuvwxyz", 2, 100, 120));
        Assert.Equal(BattleHelperPanelModel.MaxChars, Line(new string('a', 40), 0.25, 98, 99).Length);
    }

    // Task V180-2 part 2c: the FireRed panel showed "Quick Attac x1 57-68%". Every Gen 1-3 move (1-354) keeps its whole name on
    // the longest move line ("x1/4 99%-KO"), and a name too long for the line is cut, never the numbers.
    [Fact]
    public void MoveLinesKeepEveryGen1To3MoveNameWhole()
    {
        string Line(string move, double multiplier, int min, int max) =>
            BattleHelperPanelModel.MoveLine(new BattleMoveAdvice(move, "Normal", 40, multiplier, 1, 1, min, max, true));
        foreach (var move in PKHeX.Core.GameInfo.Strings.Move.Skip(1).Take(354))
        {
            Assert.Equal($"{move} x1/4 99%-KO", Line(move, 0.25, 99, 120));
        }

        Assert.Equal("Quick Attack x1 57-68%", Line("Quick Attack", 1, 57, 68));
        Assert.Equal("Abcdefghijklmnopqrstuvw x2 KO", Line("Abcdefghijklmnopqrstuvwxyz", 2, 100, 120));
        Assert.Equal(BattleHelperPanelModel.MaxChars, Line(new string('a', 40), 0.25, 98, 99).Length);
    }

    [Fact]
    public void SwitchLinesSitAfterTheMovesAndTheWorstCaseFitsTheScreen()
    {
        // Four moves, an estimated foe (no live stats) and a two-line switch-in: 11 lines, 20 + 11 x 10 = 130 < 144 logical units.
        var lead = new LivePartyMon(4, "CHARMANDERX", 12, 33, 33, [10, 45, 52, 43], ["Scratch", "Growl", "Ember", "Leer"], false, new BattleStats(33, 33, 18, 16, 17, 17, 19));
        var foe = new LiveFoe(16, "PIDGEY", 3, false);
        var party = new[] { lead, Pikachu() };
        var advice = BattleHelper.Advise(1, lead, foe);
        var swap = BattleHelper.AdviseSwitch(1, party, foe)! with { BetterThanLead = true };
        var lines = BattleHelperPanelModel.Lines(advice, swap);
        Assert.Equal(11, lines.Count);
        Assert.Equal("Best switch-in: PIKACHU", lines[8]);
        Assert.Equal("Damage is an estimate", lines[^1]);
        Assert.All(lines, l => Assert.True(l.Length <= BattleHelperPanelModel.MaxChars, l));
        Assert.Equal(BattleHelperPanelModel.Lines(advice), BattleHelperPanelModel.Lines(advice, null));
        Assert.DoesNotContain(BattleHelperPanelModel.Lines(advice), l => l.Contains("switch-in", StringComparison.Ordinal));
    }

    [Fact]
    public void SwitchAdviceSettingDefaultsToOffIsRememberedAndClassicClearsIt()
    {
        var store = new PlayerSettingsStore(root);
        Assert.False(store.ReadSwitchAdvice());
        store.SaveSwitchAdvice(true);
        Assert.True(new PlayerSettingsStore(root).ReadSwitchAdvice());
        Assert.False(store.ReadBattleHelper());
        store.ClearHelpers();
        Assert.False(store.ReadSwitchAdvice());
    }

    [Fact]
    public void PauseMenuHasASwitchAdviceRowRightAfterTheBattleHelper()
    {
        var setting = new BattleHelperSetting();
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), battle: new BattleHelperSetting(), route: new RouteHelperSetting());
        menu.AddSwitchAdvice(setting);
        var labels = menu.Labels().ToArray();
        Assert.Equal(Array.IndexOf(labels, "Battle helper: Off") + 1, Array.IndexOf(labels, "Switch advice: Off"));
        while (menu.Selected != MenuRow.SwitchAdvice)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuAction.SwitchAdviceChanged, menu.Handle(MenuInput.Accept));
        Assert.True(setting.On);
        Assert.Equal("Switch advice: On", menu.Labels()[menu.SelectedIndex]);
        var noHelper = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting());
        noHelper.AddSwitchAdvice(new BattleHelperSetting());
        Assert.DoesNotContain(noHelper.Labels(), l => l.StartsWith("Switch advice", StringComparison.Ordinal));
    }

    [Fact]
    public void SwitchAdviceIsAGen1To3HelperWithASettingsAddress()
    {
        var feature = FeatureCatalogue.All.Single(f => f.Id == "switch-advice");
        Assert.Equal(FeatureKind.Helper, feature.Kind);
        Assert.Equal(FeatureHome.PauseMenu, feature.Home);
        Assert.Contains(SettingsIndex.Search("switch-in"), s => s.Id == "switch-advice");

        // Task V180-2: offered for Gen 1-3 handheld games, not for Gen 4 on.
        static LibraryEntry Entry(GameSystem system, string title, int generation) =>
            new(system, title, "", "USA", generation, "game.rom", "00", DateTimeOffset.UtcNow, "game.rom");
        Assert.True(feature.AppliesTo!(Entry(GameSystem.GameBoy, "Pokemon Red Version", 1)));
        Assert.True(feature.AppliesTo!(Entry(GameSystem.GameBoyColor, "Pokemon Crystal Version", 2)));
        Assert.True(feature.AppliesTo!(Entry(GameSystem.GameBoyAdvance, "Pokemon FireRed Version", 3)));
        Assert.False(feature.AppliesTo!(Entry(GameSystem.NintendoDS, "Pokemon Platinum Version", 4)));
        Assert.DoesNotContain("Gen 1 games.", SettingsIndex.Search("switch-in").Single(s => s.Id == "switch-advice").Description, StringComparison.Ordinal);
    }

    // Task V180-2: generations 1-3 have a trainer-battle foe read proven live (plans/V180-1.md); 4 on are not checked yet.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void SwitchAdviceRunsInGenerations1To3(int generation)
    {
        Assert.True(BattleHelper.SwitchAdviceGeneration(generation));
        Assert.NotNull(BattleHelper.AdviseSwitch(generation, [Pikachu(), Pidgey()], new LiveFoe(16, "PIDGEY", 3, false)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(7)]
    public void SwitchAdviceIsOffOutsideGenerations1To3(int generation)
    {
        Assert.False(BattleHelper.SwitchAdviceGeneration(generation));
        Assert.Null(BattleHelper.AdviseSwitch(generation, [Pikachu(), Pidgey()], new LiveFoe(16, "PIDGEY", 3, false)));
    }

    // Task V180-2: the --live-test-save teams (LiveCheck.MakeTestSave: blank PKM, DVs/IVs 0, no EVs, Gen 3 PID 0x10203040 + slot,
    // HP max - 3 x (slot + 1)) against the rivals read live in V180-1 (artifacts/V180-1/gen2/r1/b03.live.json, gen3/r3/b0.live.json).
    private static LivePartyMon[] Gen2Team(bool leadFainted = false) =>
    [
        new(155, "Cyndaquil", 14, leadFainted ? 0 : 31, 34, [33, 43, 108, 52], ["Tackle", "Leer", "Smokescreen", "Ember"], false, new BattleStats(leadFainted ? 0 : 31, 34, 19, 17, 21, 19, 23)),
        new(161, "Sentret", 6, 14, 20, [10, 111], ["Scratch", "Defense Curl"], false, new BattleStats(14, 20, 10, 9, 9, 10, 7)),
        new(175, "Togepi", 5, 9, 18, [45, 204], ["Growl", "Charm"], false, new BattleStats(9, 18, 7, 11, 9, 11, 7)),
    ];

    private static LivePartyMon[] Gen3Team(bool leadFainted = false) =>
    [
        new(252, "Treecko", 15, leadFainted ? 0 : 34, 37, [1, 43, 71, 98], ["Pound", "Leer", "Absorb", "Quick Attack"], false, new BattleStats(leadFainted ? 0 : 34, 37, 16, 15, 24, 21, 28)),
        new(263, "Zigzagoon", 7, 16, 22, [33, 45], ["Tackle", "Growl"], false, new BattleStats(16, 22, 9, 9, 9, 10, 14)),
        new(280, "Ralts", 6, 10, 19, [45, 93], ["Growl", "Confusion"], false, new BattleStats(10, 19, 8, 8, 10, 9, 9)),
    ];

    private static readonly LiveFoe CrystalRivalTotodile = new(158, "Totodile", 5, false, new BattleStats(21, 21, 12, 12, 10, 11, 0));
    private static readonly LiveFoe FireRedRivalSquirtle = new(7, "Squirtle", 5, false, new BattleStats(19, 19, 9, 9, 10, 11, 9));

    [Fact]
    public void TheTestTeamsAreWhatLiveTestSaveWrites()
    {
        static BattleStats Made(PKM pk, int slot, ushort species, byte level)
        {
            pk.Species = species;
            pk.CurrentLevel = level;
            if (pk is PK3 pk3)
            {
                pk3.PID = 0x10203040u + (uint)slot;
            }

            pk.ResetPartyStats();
            pk.Stat_HPCurrent = Math.Max(1, pk.Stat_HPMax - (3 * (slot + 1)));
            return LiveGameReader.StatsOf(pk)!;
        }

        LivePartyMon[] gen2 = Gen2Team(), gen3 = Gen3Team();
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(Made(new PK2(), i, (ushort)gen2[i].Species, (byte)gen2[i].Level), gen2[i].Stats);
            Assert.Equal(Made(new PK3(), i, (ushort)gen3[i].Species, (byte)gen3[i].Level), gen3[i].Stats);
        }
    }

    [Fact]
    public void Gen2SwitchAdviceAgainstTheCrystalRival()
    {
        // Cyndaquil's Tackle beats Sentret's Scratch, and Togepi has no damaging move: Sentret is named, no better.
        var advice = BattleHelper.AdviseSwitch(2, Gen2Team(), CrystalRivalTotodile)!;
        Assert.Equal("Sentret", advice.Name);
        Assert.Equal("Scratch", advice.Best!.Move);
        Assert.False(advice.BetterThanLead);

        // With Cyndaquil fainted Sentret leads; Togepi is the only other member and cannot hurt, so it is no better.
        var leadDown = BattleHelper.AdviseSwitch(2, Gen2Team(leadFainted: true), CrystalRivalTotodile)!;
        Assert.Equal("Togepi", leadDown.Name);
        Assert.Null(leadDown.Best);
        Assert.False(leadDown.BetterThanLead);
    }

    [Fact]
    public void Gen3SwitchAdviceAgainstTheFireRedRival()
    {
        // Treecko's Absorb (Grass on Water) out-hits both: Ralts's Confusion is the best of the rest, no better.
        var advice = BattleHelper.AdviseSwitch(3, Gen3Team(), FireRedRivalSquirtle)!;
        Assert.Equal("Ralts", advice.Name);
        Assert.Equal("Confusion", advice.Best!.Move);
        Assert.False(advice.BetterThanLead);

        // With Treecko fainted Zigzagoon leads with Tackle; Ralts's Confusion hits harder, so it is the better switch-in.
        var leadDown = BattleHelper.AdviseSwitch(3, Gen3Team(leadFainted: true), FireRedRivalSquirtle)!;
        Assert.Equal("Ralts", leadDown.Name);
        Assert.True(leadDown.BetterThanLead);
    }

    // Task V180-2 part 2d: the live rival battles with switch advice on (tools/win/v180-2-live-check.ps1; artifacts/V180-2/gen2/r1/b03
    // and gen3/r1/b0.live.json). Gen 2's party is the test team as dumped; Gen 3's also holds the lab Charmander in slot 4. Both
    // play-reports logged "no better switch-in"; these are the numbers behind that line.
    [Fact]
    public void TheLiveRivalBattlesGiveTheLoggedSwitchAdvice()
    {
        var gen2 = BattleHelper.AdviseSwitch(2, Gen2Team(), CrystalRivalTotodile)!;
        Assert.Equal(("Sentret", "Scratch", false), (gen2.Name, gen2.Best!.Move, gen2.BetterThanLead));

        LivePartyMon charmander = new(4, "Charmander", 5, 19, 19, [10, 45], ["Scratch", "Growl"], false, new BattleStats(19, 19, 11, 9, 12, 10, 13));
        var gen3 = BattleHelper.AdviseSwitch(3, [.. Gen3Team(), charmander], FireRedRivalSquirtle)!;
        Assert.Equal(("Ralts", "Confusion", false), (gen3.Name, gen3.Best!.Move, gen3.BetterThanLead));
        Assert.True(gen3.Best.MaxPercent > BattleHelper.AdviseSwitch(3, [Gen3Team()[0], charmander], FireRedRivalSquirtle)!.Best!.MaxPercent);
    }

    [Fact]
    public void ADoubleBattleGetsNoSwitchAdvice()
    {
        Assert.NotNull(BattleHelper.AdviseSwitch(3, Gen3Team(leadFainted: true), FireRedRivalSquirtle, doubles: false));
        Assert.Null(BattleHelper.AdviseSwitch(3, Gen3Team(leadFainted: true), FireRedRivalSquirtle, doubles: true));
    }

    // Task V181-2: the Pokémon out is the slot the game names (plans/V181-1.md); a slot that is fainted, an egg or not in the
    // party falls back to the first healthy one.
    [Fact]
    public void LeadIsTheSlotTheGameSaysIsOut()
    {
        var snapshot = new LiveSnapshot("test", [Pikachu(), Pidgey(), Charmander(hp: 0), Pikachu(egg: true)], 0, 0, 0, 0, 0);
        Assert.Equal("PIDGEY", BattleHelper.Lead(snapshot, 1)!.SpeciesName);
        Assert.Equal("PIKACHU", BattleHelper.Lead(snapshot, 0)!.SpeciesName);
        foreach (int? slot in new int?[] { null, 2, 3, 4, 6, -1 })
        {
            Assert.Same(snapshot.Party[0], BattleHelper.Lead(snapshot, slot));
        }
    }

    // Task V181-RL: the play report logs a battle helper line only for new advice (PlaySession.TrackBattle, review minor 4 of V181-5).
    [Fact]
    public void AdviceIsNewOnlyWhenThePokemonOutChanges()
    {
        BattleAdvice Advice(string mine) => new("Pidgey", 4, "Normal/Flying", mine, [], false);
        Assert.False(BattleHelper.IsNewAdvice(null, null));
        Assert.False(BattleHelper.IsNewAdvice(Advice("Charmander"), null));
        Assert.True(BattleHelper.IsNewAdvice(null, Advice("Charmander")));
        Assert.False(BattleHelper.IsNewAdvice(Advice("Charmander"), Advice("Charmander")));
        Assert.True(BattleHelper.IsNewAdvice(Advice("Charmander"), Advice("Squirtle")));
    }

    // Task V181-2: the live switches of plans/V181-1.md (Red Charmander -> Pidgey, Crystal Cyndaquil -> Sentret, FireRed Treecko ->
    // Zigzagoon). With the second slot out, the first one is a switch-in too (the old loop only looked after the first healthy slot).
    [Fact]
    public void SwitchAdviceAfterAMidBattleSwitchJudgesThePokemonOutNow()
    {
        var gen3 = BattleHelper.AdviseSwitch(3, Gen3Team(), FireRedRivalSquirtle, activeSlot: 1)!;
        Assert.Equal(("Treecko", "Absorb", true), (gen3.Name, gen3.Best!.Move, gen3.BetterThanLead));

        var gen2 = BattleHelper.AdviseSwitch(2, Gen2Team(), CrystalRivalTotodile, activeSlot: 1)!;
        Assert.Equal(("Cyndaquil", "Tackle", true), (gen2.Name, gen2.Best!.Move, gen2.BetterThanLead));

        LivePartyMon[] red =
        [
            new(4, "Charmander", 12, 28, 31, [10, 45, 52], ["Scratch", "Growl", "Ember"], false, new BattleStats(28, 31, 17, 15, 17, 17, 20)),
            new(16, "Pidgey", 8, 18, 24, [33, 28], ["Tackle", "Sand Attack"], false, new BattleStats(18, 24, 12, 11, 10, 10, 13)),
            new(25, "Pikachu", 5, 9, 18, [84, 45], ["Thunder Shock", "Growl"], false, new BattleStats(9, 18, 10, 8, 10, 10, 14)),
        ];
        var rattata = new LiveFoe(19, "Rattata", 3, false, new BattleStats(14, 14, 8, 7, 7, 7, 0));
        Assert.Equal("Charmander", BattleHelper.AdviseSwitch(1, red, rattata, activeSlot: 1)!.Name);
        Assert.Equal("Pidgey", BattleHelper.AdviseSwitch(1, red, rattata, activeSlot: 0)!.Name);
        Assert.Equal("Pidgey", BattleHelper.AdviseSwitch(1, red, rattata)!.Name);
    }
}
