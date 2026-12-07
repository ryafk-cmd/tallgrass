using System.Buffers.Binary;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V136-4: the end-of-battle detector. Battle state comes through LiveEncounterReader from hand-built mode bytes (Red,
/// Crystal, Emerald); parties are hand-built LiveSnapshots. Not run against a live game (UNVERIFIED, plans/V136-4.md).</summary>
public class BattleRecapTests
{
    private enum Mode { Idle, Wild, Trainer }

    /// <summary>Game memory for one generation; Set() changes the battle bytes and Read() runs the real encounter reader.</summary>
    private sealed class Rig
    {
        private readonly string _game;
        private readonly byte[] _wram = new byte[0x4000];
        private readonly byte[] _ewram = new byte[0x40000];
        private readonly byte[] _iwram = new byte[0x8000];

        public Rig(string game)
        {
            _game = game;
            Set(Mode.Idle);
        }

        public string Game => _game;

        public void Set(Mode mode, int foeLevel = 5)
        {
            switch (_game)
            {
                case "pokered":
                    _wram[0xD057 - 0xC000] = (byte)(mode == Mode.Idle ? 0 : mode == Mode.Wild ? 1 : 2);
                    _wram[0xCFE5 - 0xC000] = 0x24; // Pidgey
                    _wram[0xCFF3 - 0xC000] = (byte)foeLevel;
                    break;
                case "pokecrystal":
                    _wram[0xD22D - 0xC000] = (byte)(mode == Mode.Idle ? 0 : mode == Mode.Wild ? 1 : 2);
                    _wram[0xD206 - 0xC000] = 19; // Rattata
                    _wram[0xD213 - 0xC000] = (byte)foeLevel;
                    break;
                default:
                    var foe = new PK3 { Species = 263, PID = 1, TID16 = 12345, SID16 = 54321, CurrentLevel = (byte)foeLevel };
                    foe.ResetPartyStats();
                    foe.RefreshChecksum();
                    foe.PartyBytes(encrypted: true).CopyTo(_ewram, 0x24744);
                    BinaryPrimitives.WriteUInt32LittleEndian(_iwram.AsSpan(0x22C4), mode == Mode.Idle ? 0x08000001u : 0x08038421u);
                    BinaryPrimitives.WriteUInt32LittleEndian(_ewram.AsSpan(0x22FEC), mode == Mode.Trainer ? 8u : 0u);
                    break;
            }
        }

        public LiveEncounterSnapshot? Read()
        {
            var map = LiveMap.All.Single(m => m.Id == _game);
            IReadOnlyGameMemory memory = _game == "pokeemerald"
                ? new CompositeGameMemory([new ByteArrayGameMemory(0x02000000, _ewram), new ByteArrayGameMemory(0x03000000, _iwram)])
                : new ByteArrayGameMemory(0xC000, _wram);
            return LiveEncounterReader.Read(memory, map);
        }
    }

    private static LivePartyMon Mon(int species, string name, int level, int hp = 20, int exp = 100, bool egg = false) =>
        new(species, name, level, hp, 30, [], [], Egg: egg, Exp: exp);

    private static LiveSnapshot Snap(string game, params LivePartyMon[] party) => new(game, party, 0, 0, 0, 0, 0);

    private static LivePartyMon Starter(int level = 10, int hp = 20, int exp = 100) => Mon(4, "Charmander", level, hp, exp);

    public static TheoryData<string> Games => new() { "pokered", "pokecrystal", "pokeemerald" };

    /// <summary>Plays out one battle: a few idle polls, the battle polls, then the first idle poll after it. Returns that last result.</summary>
    private static BattleRecap? Fight(Rig rig, Mode mode, LiveSnapshot before, LiveSnapshot after, int foeLevel = 5)
    {
        var d = new BattleRecapDetector();
        rig.Set(Mode.Idle);
        Assert.Null(d.Observe(rig.Read(), before));
        rig.Set(mode, foeLevel);
        Assert.Null(d.Observe(rig.Read(), before));
        Assert.Null(d.Observe(rig.Read(), before));
        rig.Set(Mode.Idle);
        return d.Observe(rig.Read(), after);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void WildWinWithALevelUp(string game)
    {
        var recap = Fight(new Rig(game), Mode.Wild, Snap(game, Starter(10, 20, 100)), Snap(game, Starter(11, 12, 180)))!;

        Assert.Equal((BattleKind.Wild, BattleOutcome.Won, 1, 1), (recap.Kind, recap.Outcome, recap.Standing, recap.PartySize));
        Assert.Equal(["Charmander Lv 11"], recap.LevelUps);
        Assert.NotNull(recap.Foe);
        Assert.Equal("Beat wild " + recap.Foe!.SpeciesName + " Lv 5 · 1 of 1 standing · Charmander Lv 11", recap.Summary());
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void WildWinWithoutALevelUpHasNoLevelUps(string game)
    {
        var recap = Fight(new Rig(game), Mode.Wild, Snap(game, Starter(10, 20, 100)), Snap(game, Starter(10, 9, 130)))!;
        Assert.Equal(BattleOutcome.Won, recap.Outcome);
        Assert.Empty(recap.LevelUps);
        Assert.DoesNotContain("Lv 10", recap.Summary().Split('·')[^1]);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void WildCatchGrowsThePartyByTheFoesSpecies(string game)
    {
        var rig = new Rig(game);
        rig.Set(Mode.Wild);
        var foe = rig.Read()!.Foe!;
        var recap = Fight(rig, Mode.Wild, Snap(game, Starter()), Snap(game, Starter(), Mon(foe.Species, foe.SpeciesName, 5, 15, 50)))!;

        Assert.Equal((BattleOutcome.Caught, 2, 2), (recap.Outcome, recap.Standing, recap.PartySize));
        Assert.StartsWith("Caught wild " + foe.SpeciesName, recap.Summary());
    }

    [Theory]
    [InlineData("pokered")]
    [InlineData("pokeemerald")]
    public void WildFleeNeedsGen1Or3AndNothingChanging(string game)
    {
        var recap = Fight(new Rig(game), Mode.Wild, Snap(game, Starter()), Snap(game, Starter(10, 14)))!;
        Assert.Equal(BattleOutcome.Fled, recap.Outcome);
        Assert.StartsWith("Got away from wild ", recap.Summary());
    }

    [Fact]
    public void Gen2GivesNoFledLineBecauseTheBugContestKeepsACaughtMonOutsideTheParty()
    {
        Assert.Null(Fight(new Rig("pokecrystal"), Mode.Wild, Snap("pokecrystal", Starter()), Snap("pokecrystal", Starter())));
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void WildLossWhenEveryMonIsAtZeroHp(string game)
    {
        var recap = Fight(new Rig(game), Mode.Wild, Snap(game, Starter(), Mon(25, "Pikachu", 8)), Snap(game, Starter(10, 0), Mon(25, "Pikachu", 8, 0)))!;
        Assert.Equal((BattleOutcome.Lost, 0, 2), (recap.Outcome, recap.Standing, recap.PartySize));
        Assert.StartsWith("Lost to wild ", recap.Summary());
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void TrainerWinAndLossCarryNoFoe(string game)
    {
        var won = Fight(new Rig(game), Mode.Trainer, Snap(game, Starter(10, 20, 100)), Snap(game, Starter(10, 5, 220)))!;
        Assert.Equal((BattleKind.Trainer, BattleOutcome.Won, null), (won.Kind, won.Outcome, won.Foe));
        Assert.Equal("Beat a trainer · 1 of 1 standing", won.Summary());

        var lost = Fight(new Rig(game), Mode.Trainer, Snap(game, Starter()), Snap(game, Starter(10, 0)))!;
        Assert.Equal((BattleKind.Trainer, BattleOutcome.Lost), (lost.Kind, lost.Outcome));
        Assert.Equal("Lost to a trainer · 0 of 1 standing", lost.Summary());
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void TrainerBattleWithoutExpGivesNoLine(string game)
    {
        Assert.Null(Fight(new Rig(game), Mode.Trainer, Snap(game, Starter()), Snap(game, Starter(10, 5))));
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void FirstPollInsideABattleHasNoBaselineSoNoLine(string game)
    {
        var rig = new Rig(game);
        var d = new BattleRecapDetector();
        rig.Set(Mode.Wild);
        Assert.Null(d.Observe(rig.Read(), Snap(game, Starter(10, 20, 100))));
        rig.Set(Mode.Idle);
        Assert.Null(d.Observe(rig.Read(), Snap(game, Starter(11, 10, 200))));
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void AResetMidBattleMeansALoadedStateNeverMakesALine(string game)
    {
        var rig = new Rig(game);
        var d = new BattleRecapDetector();
        var before = Snap(game, Starter(10, 20, 100));
        rig.Set(Mode.Idle);
        Assert.Null(d.Observe(rig.Read(), before));
        rig.Set(Mode.Wild);
        Assert.Null(d.Observe(rig.Read(), before));
        d.Reset();   // a pre-battle state was loaded: the party is back to what it was
        rig.Set(Mode.Idle);
        Assert.Null(d.Observe(rig.Read(), before));   // without the reset this poll would read as "got away"
        rig.Set(Mode.Wild);
        d.Reset();
        Assert.Null(d.Observe(rig.Read(), before));   // reset inside a battle: that battle has no baseline either
        rig.Set(Mode.Idle);
        Assert.Null(d.Observe(rig.Read(), Snap(game, Starter(11, 10, 200))));
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void ANullReadIsSkippedAndNeverEndsOrStartsABattle(string game)
    {
        var rig = new Rig(game);
        var d = new BattleRecapDetector();
        var before = Snap(game, Starter(10, 20, 100));
        rig.Set(Mode.Idle);
        Assert.Null(d.Observe(rig.Read(), before));
        rig.Set(Mode.Wild);
        Assert.Null(d.Observe(rig.Read(), before));
        Assert.Null(d.Observe(null, Snap(game, Starter(10, 20, 100))));       // the encounter read failed mid-battle
        Assert.Null(d.Observe(rig.Read(), null));                              // the party read failed mid-battle
        rig.Set(Mode.Idle);
        Assert.Null(d.Observe(null, Snap(game, Starter(11, 10, 200))));       // and one on the first poll after
        var recap = d.Observe(rig.Read(), Snap(game, Starter(11, 10, 200)));
        Assert.Equal(BattleOutcome.Won, recap!.Outcome);
    }

    [Fact]
    public void FullPartyWithNoExpChangeIsNotCalledFled()
    {
        var six = Enumerable.Range(0, 6).Select(i => Mon(10 + i, "Mon" + i, 10, 20, 100 + i)).ToArray();
        Assert.Null(Fight(new Rig("pokered"), Mode.Wild, Snap("pokered", six), Snap("pokered", six)));
    }

    [Fact]
    public void AllLevel100WithNoExpChangeIsNotCalledFled()
    {
        var team = new[] { Mon(6, "Charizard", 100, 300, 1_000_000) };
        Assert.Null(Fight(new Rig("pokered"), Mode.Wild, Snap("pokered", team), Snap("pokered", team)));
    }

    [Fact]
    public void ChangedSpeciesMultisetGivesNoLine()
    {
        // A trade-evolution or a swap mid-battle: neither a win nor a catch can be proven.
        Assert.Null(Fight(new Rig("pokered"), Mode.Wild, Snap("pokered", Starter()), Snap("pokered", Mon(5, "Charmeleon", 16, 30, 400))));
    }

    [Fact]
    public void ACatchNeedsTheNewestMonToBeTheFoesSpecies()
    {
        var rig = new Rig("pokered");
        var recap = Fight(rig, Mode.Wild, Snap("pokered", Starter()), Snap("pokered", Starter(), Mon(25, "Pikachu", 5)));
        Assert.Null(recap); // party +1 but not the Pidgey the foe was
    }

    [Fact]
    public void WipedBeforeAndAfterGivesNoLine()
    {
        // No standing mon at the baseline: the battle cannot be a loss to this fight.
        Assert.Null(Fight(new Rig("pokered"), Mode.Wild, Snap("pokered", Starter(10, 0)), Snap("pokered", Starter(10, 0))));
    }

    [Fact]
    public void EggsDoNotCountAsPartyMembers()
    {
        var egg = Mon(175, "Togepi", 1, 0, 0, egg: true);
        var recap = Fight(new Rig("pokecrystal"), Mode.Wild, Snap("pokecrystal", Starter(10, 20, 100), egg), Snap("pokecrystal", Starter(10, 0, 160), egg))!;
        Assert.Equal((BattleOutcome.Lost, 0, 1), (recap.Outcome, recap.Standing, recap.PartySize));
    }

    [Fact]
    public void DuplicateSpeciesDoNotGetLevelUpText()
    {
        var before = Snap("pokered", Starter(10, 20, 100), Starter(10, 20, 100));
        var after = Snap("pokered", Starter(11, 20, 180), Starter(10, 20, 100));
        var recap = Fight(new Rig("pokered"), Mode.Wild, before, after)!;
        Assert.Equal(BattleOutcome.Won, recap.Outcome);
        Assert.Empty(recap.LevelUps);
    }

    [Fact]
    public void TwoBattlesInARowEachGetTheirOwnRecap()
    {
        var rig = new Rig("pokered");
        var d = new BattleRecapDetector();
        var a = Snap("pokered", Starter(10, 20, 100));
        var b = Snap("pokered", Starter(10, 8, 150));
        var c = Snap("pokered", Starter(10, 2, 200));
        rig.Set(Mode.Idle);
        Assert.Null(d.Observe(rig.Read(), a));
        rig.Set(Mode.Wild);
        Assert.Null(d.Observe(rig.Read(), a));
        rig.Set(Mode.Idle);
        Assert.Equal(BattleOutcome.Won, d.Observe(rig.Read(), b)!.Outcome);
        Assert.Null(d.Observe(rig.Read(), b));    // idle again: no repeat
        rig.Set(Mode.Wild);
        Assert.Null(d.Observe(rig.Read(), b));
        rig.Set(Mode.Idle);
        Assert.Equal(BattleOutcome.Won, d.Observe(rig.Read(), c)!.Outcome);
    }

    [Fact]
    public void AnUnknownGameGivesNoLine()
    {
        var rig = new Rig("pokered");
        var d = new BattleRecapDetector();
        rig.Set(Mode.Idle);
        d.Observe(rig.Read(), Snap("pokeplatinum", Starter(10, 20, 100)));
        rig.Set(Mode.Wild);
        d.Observe(rig.Read(), Snap("pokeplatinum", Starter(10, 20, 100)));
        rig.Set(Mode.Idle);
        Assert.Null(d.Observe(rig.Read(), Snap("pokeplatinum", Starter(11, 5, 200))));
    }

    [Fact]
    public void ShinyAndUnknownFoeWordingInTheSummary()
    {
        var shiny = new BattleRecap(BattleKind.Wild, new LiveFoe(16, "Pidgey", 5, true), BattleOutcome.Caught, 2, 2, []);
        Assert.Equal("Caught wild shiny Pidgey Lv 5 · 2 of 2 standing", shiny.Summary());
        var unknown = new BattleRecap(BattleKind.Wild, null, BattleOutcome.Won, 1, 3, ["A Lv 2", "B Lv 3"]);
        Assert.Equal("Beat a wild Pokémon · 1 of 3 standing · A Lv 2, B Lv 3", unknown.Summary());
    }

    [Fact]
    public void LiveGameReaderFillsExpForPk1Pk2AndPk3()
    {
        var pk1 = new PK1 { Species = 4, CurrentLevel = 12, EXP = 1500 };
        pk1.ResetPartyStats();
        var wram = new byte[0x2000];
        wram[0xD163 - 0xC000] = 1;
        pk1.PartyBytes().CopyTo(wram, 0xD16B - 0xC000);
        var red = LiveGameReader.Read(new ByteArrayGameMemory(0xC000, wram), LiveMap.All.Single(m => m.Id == "pokered"))!;
        Assert.Equal(1500, red.Party[0].Exp);

        var pk2 = new PK2 { Species = 155, CurrentLevel = 14, EXP = 2100 };
        pk2.ResetPartyStats();
        wram = new byte[0x2000];
        wram[0xDCD7 - 0xC000] = 1;
        pk2.PartyBytes().CopyTo(wram, 0xDCDF - 0xC000);
        var crystal = LiveGameReader.Read(new ByteArrayGameMemory(0xC000, wram), LiveMap.All.Single(m => m.Id == "pokecrystal"))!;
        Assert.Equal(2100, crystal.Party[0].Exp);

        var pk3 = new PK3 { PID = 0x10203040, Language = 2, Species = 255, CurrentLevel = 12, EXP = 1728 };
        pk3.ResetPartyStats();
        pk3.RefreshChecksum();
        var ewram = new byte[0x40000];
        var iwram = new byte[0x8000];
        iwram[0x4350] = 1;
        pk3.PartyBytes(encrypted: true).CopyTo(iwram, 0x4360);
        var ruby = LiveGameReader.Read(new CompositeGameMemory([new ByteArrayGameMemory(0x02000000, ewram), new ByteArrayGameMemory(0x03000000, iwram)]),
            LiveMap.All.Single(m => m.Id == "pokeruby"))!;
        Assert.Equal(1728, ruby.Party[0].Exp);
    }
}
