using System.Buffers.Binary;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-34: the "May I catch this?" line. Golden cases are built byte fixtures (the repo holds no real memory dumps):
/// game memory written at the addresses each bundled live map names (the same layout LiveGameReaderTests and
/// LiveEncounterOpponentTests use), then read with the real LiveGameReader and LiveEncounterReader.</summary>
public class NuzlockeCatchCheckTests
{
    /// <summary>Game Boy WRAM (C000-FFFF) or GBA EWRAM + IWRAM, written by address.</summary>
    private sealed class Ram
    {
        private readonly byte[] _wram = new byte[0x4000];
        private readonly byte[] _ewram = new byte[0x40000];
        private readonly byte[] _iwram = new byte[0x8000];

        public void Write(uint address, ReadOnlySpan<byte> bytes) => bytes.CopyTo(address switch
        {
            >= 0x03000000 => _iwram.AsSpan((int)(address - 0x03000000)),
            >= 0x02000000 => _ewram.AsSpan((int)(address - 0x02000000)),
            _ => _wram.AsSpan((int)(address - 0xC000)),
        });

        public void Byte(uint address, int value) => Write(address, [(byte)value]);

        public void U32(uint address, uint value)
        {
            var b = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(b, value);
            Write(address, b);
        }

        public IReadOnlyGameMemory Memory(int generation) => generation == 3
            ? new CompositeGameMemory([new ByteArrayGameMemory(0x02000000, _ewram), new ByteArrayGameMemory(0x03000000, _iwram)])
            : new ByteArrayGameMemory(0xC000, _wram);
    }

    /// <summary>One game per generation, the wild foe its fixture meets, and the map key the fixture's map bytes give.</summary>
    public static TheoryData<string, int, int, string> Games => new()
    {
        { "pokered", 1, 16, "0:38" },       // Pidgey
        { "pokecrystal", 2, 16, "24:7" },   // Pidgey
        { "pokeemerald", 3, 263, "1:0" },   // Zigzagoon
    };

    private static LiveMap Map(string id) => LiveMap.All.Single(m => m.Id == id);

    private static T Mon<T>(T pk, ushort species, byte level, ushort[] moves) where T : PKM
    {
        pk.Species = species;
        pk.CurrentLevel = level;
        pk.SetMoves(moves);
        pk.ResetPartyStats();
        if (pk is PK3)
        {
            pk.RefreshChecksum();
        }

        return pk;
    }

    /// <summary>Gen 1 battle struct (internal species, HP +1, level +0E, max HP +0F) or Gen 2 (national species, level +0D, HP +10, max HP +12).</summary>
    private static byte[] BattleStruct(int generation, byte species, int level, int hp, int maxHp)
    {
        var s = new byte[0x20];
        void Word(int at, int v) => BinaryPrimitives.WriteUInt16BigEndian(s.AsSpan(at), (ushort)v);
        s[0] = species;
        if (generation == 1)
        {
            Word(0x01, hp);
            s[0x0E] = (byte)level;
            Word(0x0F, maxHp);
        }
        else
        {
            s[0x0D] = (byte)level;
            Word(0x10, hp);
            Word(0x12, maxHp);
        }

        return s;
    }

    /// <summary>A game in a battle with one Charmander Lv12 in the party. <paramref name="mode"/>: 0 overworld, 1 wild, 2 trainer.
    /// <paramref name="badFoe"/> garbles the foe the way a torn read would (Gen 1-2: level 0; Gen 3: a byte of the encrypted slot flipped).</summary>
    private static (LiveSnapshot? Snapshot, LiveEncounterSnapshot? Encounter) Read(string id, int mode = 1, bool badFoe = false, bool badParty = false)
    {
        var map = Map(id);
        var e = map.Encounter!;
        var ram = new Ram();
        if (map.Generation == 1)
        {
            ram.Byte(0xD163, 1);
            ram.Write(0xD16B, Mon(new PK1(), 4, 12, [10, 45]).PartyBytes());
            ram.Byte(0xD35E, 38);
            ram.Byte(e.Battle!.Address!.Value, mode);
            ram.Write(e.EnemyMon!.Address!.Value, BattleStruct(1, 0x24, badFoe ? 0 : 5, 12, 15)); // internal 0x24 = Pidgey
        }
        else if (map.Generation == 2)
        {
            ram.Byte(0xDCD7, 1);
            ram.Write(0xDCDF, Mon(new PK2(), 4, 12, [10, 45]).PartyBytes());
            ram.Byte(0xDCB5, 24);
            ram.Byte(0xDCB6, 7);
            ram.Byte(e.Battle!.Address!.Value, mode);
            ram.Write(e.EnemyMon!.Address!.Value, BattleStruct(2, 16, badFoe ? 0 : 5, 12, 15));
        }
        else
        {
            const uint block1 = 0x02025A00, block2 = 0x02024A54;
            ram.U32(0x03005D8C, block1);
            ram.U32(0x03005D90, block2);
            ram.Byte(0x020244E9, 1);
            ram.Write(0x020244EC, Mon(new PK3 { PID = 0x10203040, Language = 2 }, 4, 12, [10, 45]).PartyBytes(encrypted: true));
            ram.Byte(block1 + 4, 1);
            ram.Byte(block1 + 5, 0);
            ram.U32(e.Callback2!.Address!.Value, mode == 0 ? 0x08000001u : e.BattleCallback);
            ram.U32(e.TypeFlags!.Address!.Value, mode == 2 ? 8u : mode == 3 ? 0x2000u : 0u);
            var foe = new PK3 { Species = 263, PID = 7, TID16 = 1, SID16 = 2, CurrentLevel = 3 };
            foe.ResetPartyStats();
            foe.RefreshChecksum();
            var bytes = foe.PartyBytes(encrypted: true);
            if (badFoe)
            {
                bytes[0x30] ^= 0x5A; // inside the encrypted data: the checksum no longer matches
            }

            ram.Write(e.Foe!.Address!.Value, bytes);
        }

        if (badParty)
        {
            // a party count of 9 is no party a game can hold: the whole read is rejected
            ram.Byte(map.Generation switch { 1 => 0xD163u, 2 => 0xDCD7u, _ => 0x020244E9u }, 9);
        }

        var memory = ram.Memory(map.Generation);
        var snapshot = LiveGameReader.Read(memory, map);
        return (snapshot is not null && LivePanelModel.IsSane(snapshot, map.Generation) ? snapshot : null, LiveEncounterReader.Read(memory, map));
    }

    private static NuzlockeState Run(NuzlockeRules? rules = null) => new()
    {
        GameId = "test",
        Rules = rules ?? NuzlockeRules.Classic,
        Mons = [new NuzlockeMon { Id = 1, Species = 4, SpeciesName = "Charmander", Level = 12, InParty = true, Route = "start" }],
        NextId = 2,
    };

    private static CatchAnswer? Ask(NuzlockeState? state, string id, int mode = 1, bool badFoe = false, bool badParty = false)
    {
        var (snapshot, encounter) = Read(id, mode, badFoe, badParty);
        return NuzlockeCatchCheck.Answer(state, snapshot, encounter, Map(id).Generation);
    }

    // ---- golden cases: Gen 1, 2 and 3 ----

    [Theory]
    [MemberData(nameof(Games))]
    public void TheFixtureReadsTheFoeAndTheMap(string id, int generation, int foe, string mapKey)
    {
        var (snapshot, encounter) = Read(id);

        Assert.Equal(generation, Map(id).Generation);
        Assert.Equal(mapKey, NuzlockeTracker.MapKey(snapshot!));
        Assert.Equal(foe, encounter!.Foe!.Species);
        Assert.Equal(foe, encounter.Opponent!.Species);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void AFreshRouteAndANewSpeciesIsAllowed(string id, int generation, int foe, string mapKey)
    {
        var answer = Ask(Run(), id)!;

        Assert.Equal(CatchVerdict.Allowed, answer.Verdict);
        Assert.Equal("Allowed", answer.Text);
        Assert.Equal($"May I catch {NuzlockeFixes.SpeciesName(foe)}?", answer.Question);
        Assert.True(generation is >= 1 and <= 3 && mapKey.Length > 0);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void ARouteThatGaveItsCatchIsNotAllowed(string id, int generation, int foe, string mapKey)
    {
        var state = Run();
        state.Mons.Add(new NuzlockeMon { Id = 2, Species = 19, SpeciesName = "Rattata", Route = mapKey });
        state.Routes.Add(new NuzlockeRoute { MapKey = mapKey, Species = 19, SpeciesName = "Rattata" });

        var answer = Ask(state, id)!;

        Assert.Equal((CatchVerdict.NotAllowed, "Not allowed: route used"), (answer.Verdict, answer.Text));
        Assert.True(generation > 0 && foe > 0);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void ASpeciesTheRunAlreadyHasIsADuplicate(string id, int generation, int foe, string mapKey)
    {
        var state = Run();
        state.Mons.Add(new NuzlockeMon { Id = 2, Species = foe, SpeciesName = NuzlockeFixes.SpeciesName(foe), Route = "9:9" });
        state.Routes.Add(new NuzlockeRoute { MapKey = "9:9", Species = foe });

        var answer = Ask(state, id)!;

        Assert.Equal((CatchVerdict.NotAllowed, "Not allowed: duplicate"), (answer.Verdict, answer.Text));
        Assert.Equal("Route stays open", answer.Hint);
        Assert.True(generation > 0 && mapKey != "9:9");
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void ATornFoeReadIsNotSureNeverAllowed(string id, int generation, int foe, string mapKey)
    {
        var answer = Ask(Run(), id, badFoe: true)!;

        Assert.Equal((CatchVerdict.NotSure, "Not sure: Pokémon not read"), (answer.Verdict, answer.Text));
        Assert.True(generation > 0 && foe > 0 && mapKey.Length > 0);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void ARejectedPartyReadIsNotSure(string id, int generation, int foe, string mapKey)
    {
        var answer = Ask(Run(), id, badParty: true)!;

        Assert.Equal((CatchVerdict.NotSure, "Not sure: map not read"), (answer.Verdict, answer.Text));
        Assert.Equal($"May I catch {NuzlockeFixes.SpeciesName(foe)}?", answer.Question);
        Assert.True(generation > 0 && mapKey.Length > 0);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void TrainerBattlesAndTheOverworldShowNoLine(string id, int generation, int foe, string mapKey)
    {
        Assert.Null(Ask(Run(), id, mode: 2));
        Assert.Null(Ask(Run(), id, mode: 0));
        Assert.True(generation > 0 && foe > 0 && mapKey.Length > 0);
    }

    // ---- the run's rules (V200-33) and hand edits (V200-32) ----

    [Fact]
    public void WithTheDupesClauseOffADuplicateIsAllowed()
    {
        var state = Run(NuzlockeRules.Custom(dupesClause: false, firstEncounterOnly: true, levelCaps: true, noBattleItems: false));
        state.Mons.Add(new NuzlockeMon { Id = 2, Species = 263, SpeciesName = "Zigzagoon", Route = "9:9" });

        Assert.Equal(CatchVerdict.Allowed, Ask(state, "pokeemerald")!.Verdict);
    }

    [Fact]
    public void WithFirstEncounterOnlyOffAUsedRouteIsAllowed()
    {
        var state = Run(NuzlockeRules.Custom(dupesClause: true, firstEncounterOnly: false, levelCaps: false, noBattleItems: false));
        state.Routes.Add(new NuzlockeRoute { MapKey = "1:0", Species = 19, SpeciesName = "Rattata" });

        Assert.Equal(CatchVerdict.Allowed, Ask(state, "pokeemerald")!.Verdict);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARouteMarkedByHandIsNotAllowed(bool failed)
    {
        var state = Run();
        Assert.NotNull(NuzlockeFixes.MarkRoute(state, "0:38", failed));

        Assert.Equal("Not allowed: route used", Ask(state, "pokered")!.Text);

        NuzlockeFixes.Undo(state);
        Assert.Equal(CatchVerdict.Allowed, Ask(state, "pokered")!.Verdict);
    }

    [Fact]
    public void ACatchAddedByHandMakesTheSpeciesADuplicate()
    {
        var state = Run();
        NuzlockeFixes.AddCatch(state, "3:3", 16, "Pidgey", 4);

        Assert.Equal("Not allowed: duplicate", Ask(state, "pokecrystal")!.Text);
    }

    [Fact]
    public void ADeadMonOfTheSpeciesStillCountsAsOwned()
    {
        var state = Run();
        state.Mons.Add(new NuzlockeMon { Id = 2, Species = 16, SpeciesName = "Pidgey", Route = "3:3", Alive = false });

        Assert.Equal("Not allowed: duplicate", Ask(state, "pokered")!.Text);
    }

    [Fact]
    public void NoRunOrARunSwitchedOffShowsNoLine()
    {
        Assert.Null(Ask(null, "pokered"));
        var off = Run();
        off.Active = false;
        Assert.Null(Ask(off, "pokered"));
    }

    [Fact]
    public void AFoeTheTwoReadsDisagreeOnIsNotSure()
    {
        var (snapshot, encounter) = Read("pokeemerald");
        var torn = encounter! with { Opponent = encounter.Opponent! with { Species = 19 } };

        Assert.Equal(CatchVerdict.NotSure, NuzlockeCatchCheck.Answer(Run(), snapshot, torn, 3)!.Verdict);
        Assert.Equal(CatchVerdict.NotSure, NuzlockeCatchCheck.Answer(Run(), snapshot, encounter with { Opponent = null }, 3)!.Verdict);
    }

    [Fact]
    public void ALostBattleReadMidBattleIsNotSureAndTheOverworldClearsIt()
    {
        var check = new NuzlockeCatchCheck();
        var (snapshot, wild) = Read("pokered");
        var (_, idle) = Read("pokered", mode: 0);

        Assert.Null(check.Update(Run(), snapshot, null, 1)); // no battle seen yet: nothing to say
        Assert.Equal(CatchVerdict.Allowed, check.Update(Run(), snapshot, wild, 1)!.Verdict);
        var lost = check.Update(Run(), snapshot, null, 1)!;
        Assert.Equal((CatchVerdict.NotSure, "Not sure: battle not read", "May I catch this?"), (lost.Verdict, lost.Text, lost.Question));
        Assert.Null(check.Update(Run(), snapshot, idle, 1));
        Assert.Null(check.Update(Run(), snapshot, null, 1));
    }

    // ---- the Nuzlocke column ----

    [Fact]
    public void TheColumnShowsTheQuestionAndAnswerUnderItsTitle()
    {
        var state = Run();
        state.Mons.Add(new NuzlockeMon { Id = 2, Species = 16, SpeciesName = "Pidgey", Route = "3:3" });
        var answer = Ask(state, "pokered");

        var lines = NuzlockePanelModel.Lines(state, 20, catchAnswer: answer);

        Assert.Equal(("May I catch Pidgey?", NuzlockeLineKind.Header), (lines[1].Text, lines[1].Kind));
        Assert.Equal(("Not allowed: duplicate", NuzlockeLineKind.Dead), (lines[2].Text, lines[2].Kind));
        Assert.Equal(("Route stays open", NuzlockeLineKind.Dim), (lines[3].Text, lines[3].Kind));
        Assert.All(lines, l => Assert.True(l.Text.Length <= NuzlockePanelModel.Width));
        Assert.DoesNotContain(NuzlockePanelModel.Lines(state, 20), l => l.Text.StartsWith("May I catch", StringComparison.Ordinal));
        Assert.Equal(NuzlockeLineKind.Normal, NuzlockePanelModel.Lines(Run(), 20, catchAnswer: Ask(Run(), "pokered"))[2].Kind);
        Assert.Equal(NuzlockeLineKind.Warn, NuzlockePanelModel.Lines(Run(), 20, catchAnswer: Ask(Run(), "pokered", badFoe: true))[2].Kind);
    }

    [Fact]
    public void EveryLineFitsTheColumnForTheLongestName()
    {
        foreach (var verdict in new[] { new CatchAnswer(CatchVerdict.NotAllowed, "Crabominable", "route used"), new CatchAnswer(CatchVerdict.NotSure, "", "battle not read") })
        {
            Assert.True(verdict.Question.Length <= NuzlockePanelModel.Width, verdict.Question);
            Assert.True(verdict.Text.Length <= NuzlockePanelModel.Width, verdict.Text);
        }

        // The toast fits a Game Boy screen (160 px of 8 px characters), the narrowest the Player shows (the run of 15 Nov cut a longer one).
        foreach (var verdict in new[] { CatchVerdict.Allowed, CatchVerdict.NotAllowed, CatchVerdict.NotSure })
        {
            foreach (var reason in new[] { NuzlockeCatchCheck.RouteUsed, NuzlockeCatchCheck.Duplicate })
            {
                var text = new CatchAnswer(verdict, "Charmander", reason).ToastText;
                Assert.True(text.Length <= 20, text);
            }
        }

        Assert.Equal("No catch: route used", new CatchAnswer(CatchVerdict.NotAllowed, "Pidgey", NuzlockeCatchCheck.RouteUsed).ToastText);
    }

    [Fact]
    public void Gen3TutorialBattleIsNotTreatedAsAWildCatch()
    {
        var (snapshot, encounter) = Read("pokeemerald", mode: 3);
        Assert.NotNull(encounter);
        Assert.True(encounter.InBattle);
        Assert.False(encounter.Wild);
        Assert.Null(NuzlockeCatchCheck.Answer(Run(), snapshot, encounter, 3));
    }
}
