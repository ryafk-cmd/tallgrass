using System.Buffers.Binary;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V14-4a: shiny rules, the live encounter reader, the hunt tracker, its store, the pause-menu rows and the panel line.
/// The real-game check is tools/win/v14-4-check.ps1.</summary>
public class ShinyHuntTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-shiny-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    // ---- rules ----

    [Theory]
    [InlineData(0x2A, 0xAA, true)]    // Atk 2, Def 10, Spd 10, Spc 10
    [InlineData(0x3A, 0xAA, true)]    // Atk 3
    [InlineData(0x6A, 0xAA, true)]
    [InlineData(0x7A, 0xAA, true)]
    [InlineData(0xAA, 0xAA, true)]
    [InlineData(0xBA, 0xAA, true)]
    [InlineData(0xEA, 0xAA, true)]
    [InlineData(0xFA, 0xAA, true)]
    [InlineData(0x0A, 0xAA, false)]   // Atk 0
    [InlineData(0x1A, 0xAA, false)]
    [InlineData(0x4A, 0xAA, false)]
    [InlineData(0x5A, 0xAA, false)]
    [InlineData(0x8A, 0xAA, false)]
    [InlineData(0xCA, 0xAA, false)]
    [InlineData(0x2B, 0xAA, false)]   // Def 11
    [InlineData(0x2A, 0xBA, false)]   // Spd 11
    [InlineData(0x2A, 0xAB, false)]   // Spc 11
    [InlineData(0xFF, 0xFF, false)]
    public void Gen1And2ShinyIsTheFixedDvPattern(int attackDefense, int speedSpecial, bool shiny)
    {
        Assert.Equal(shiny, ShinyRules.IsShinyDvs((byte)attackDefense, (byte)speedSpecial));
    }

    [Theory]
    [InlineData(12345, 54321, 0, true)]     // xor of the halves equals TID xor SID: 0 < 8
    [InlineData(12345, 54321, 7, true)]
    [InlineData(12345, 54321, 8, false)]
    [InlineData(12345, 54321, 0x1234, false)]
    [InlineData(0, 0, 0, true)]
    public void Gen3ShinyIsPidXorTidXorSidBelowEight(int tid, int sid, int delta, bool shiny)
    {
        // Build a PID whose halves xor to (TID xor SID xor delta).
        var high = (ushort)(tid ^ sid ^ delta);
        var pid = ((uint)high << 16) | 0u;
        Assert.Equal(shiny, ShinyRules.IsShinyPid(pid, (ushort)tid, (ushort)sid));
    }

    [Fact]
    public void OddsAreOneIn8192ForGenerations1To3AndChanceGrowsWithTries()
    {
        Assert.Equal(8192, ShinyRules.OddsDenominator(1));
        Assert.Equal(8192, ShinyRules.OddsDenominator(2));
        Assert.Equal(8192, ShinyRules.OddsDenominator(3));
        Assert.Equal("1/8192", ShinyRules.OddsLabel(3));
        Assert.Equal(0, ShinyRules.ChanceSoFar(3, 0));
        Assert.InRange(ShinyRules.ChanceSoFar(3, 8192), 0.631, 0.633);
        Assert.True(ShinyRules.ChanceSoFar(3, 100) < ShinyRules.ChanceSoFar(3, 200));
    }

    // ---- data files ----

    [Fact]
    public void EveryGen1To3MapHasAnEncounterSection()
    {
        foreach (var map in LiveMap.All.Where(m => m.Generation <= 3))
        {
            var e = map.Encounter;
            Assert.NotNull(e);
            Assert.Equal(map.Generation switch { 1 => "gb1", 2 => "gb2", _ => "gba" }, e.Kind);
            if (map.Generation == 3)
            {
                Assert.NotNull(e.Foe?.Address);
                Assert.NotNull(e.Callback2?.Address);
                Assert.Equal(1u, e.BattleCallback & 1); // a Thumb address
                Assert.NotNull(e.TypeFlags?.Address);
            }
            else
            {
                Assert.NotNull(e.Battle?.Address);
                Assert.NotEmpty(e.WildValues);
                Assert.NotNull(e.Species?.Address);
                Assert.NotNull(e.Level?.Address);
                Assert.NotNull(e.Dvs?.Address);
            }
        }

        Assert.Null(LiveMap.All.Single(m => m.Id == "pokeplatinum").Encounter); // DS is not covered yet
    }

    // ---- encounter reader ----

    [Fact]
    public void RedReadsAShinyWildFoeAndConvertsTheInternalSpecies()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokered");
        var wram = new byte[0x4000];
        wram[0xD057 - 0xC000] = 1;
        wram[0xCFE5 - 0xC000] = 0x24;     // internal index of Pidgey
        wram[0xCFF3 - 0xC000] = 5;
        wram[0xCFF1 - 0xC000] = 0x2A;
        wram[0xCFF2 - 0xC000] = 0xAA;

        var snap = LiveEncounterReader.Read(new ByteArrayGameMemory(0xC000, wram), map)!;

        Assert.True(snap.InBattle);
        Assert.True(snap.Wild);
        Assert.Equal(new LiveFoe(16, "Pidgey", 5, true), snap.Foe);

        wram[0xCFF1 - 0xC000] = 0x0A; // not shiny
        Assert.False(LiveEncounterReader.Read(new ByteArrayGameMemory(0xC000, wram), map)!.Foe!.Shiny);
    }

    [Fact]
    public void RedTrainerBattleAndOverworldGiveNoFoe()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokered");
        var wram = new byte[0x4000];
        wram[0xCFE5 - 0xC000] = 0x24;
        wram[0xCFF3 - 0xC000] = 5;
        wram[0xD057 - 0xC000] = 2; // trainer
        var trainer = LiveEncounterReader.Read(new ByteArrayGameMemory(0xC000, wram), map)!;
        Assert.Equal((true, false, null), (trainer.InBattle, trainer.Wild, trainer.Foe));
        wram[0xD057 - 0xC000] = 0; // stale foe data from an earlier battle is not a foe
        var idle = LiveEncounterReader.Read(new ByteArrayGameMemory(0xC000, wram), map)!;
        Assert.Equal((false, false, null), (idle.InBattle, idle.Wild, idle.Foe));
        wram[0xD057 - 0xC000] = 0xFF; // lost the battle
        Assert.False(LiveEncounterReader.Read(new ByteArrayGameMemory(0xC000, wram), map)!.InBattle);
    }

    [Fact]
    public void AnImpossibleFoeIsIgnored()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokered");
        var wram = new byte[0x4000];
        wram[0xD057 - 0xC000] = 1;
        wram[0xCFE5 - 0xC000] = 0x24;
        wram[0xCFF3 - 0xC000] = 0; // level 0: the game has not filled the foe in yet
        var snap = LiveEncounterReader.Read(new ByteArrayGameMemory(0xC000, wram), map)!;
        Assert.True(snap.Wild);
        Assert.Null(snap.Foe);
    }

    [Fact]
    public void CrystalReadsTheWildFoeFromItsOwnAddresses()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokecrystal");
        var wram = new byte[0x2000];
        wram[0xD22D - 0xC000] = 1;
        wram[0xD206 - 0xC000] = 19;      // Rattata
        wram[0xD213 - 0xC000] = 4;
        wram[0xD20C - 0xC000] = 0xEA;
        wram[0xD20D - 0xC000] = 0xAA;
        var snap = LiveEncounterReader.Read(new ByteArrayGameMemory(0xC000, wram), map)!;
        Assert.Equal(new LiveFoe(19, "Rattata", 4, true), snap.Foe);
    }

    [Fact]
    public void EmeraldSeesABattleOnlyWhileCallback2IsTheBattleLoop()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokeemerald");
        var ewram = new byte[0x40000];
        var iwram = new byte[0x8000];
        var foe = new PK3 { Species = 263, PID = 0x00000000, TID16 = 12345, SID16 = 12345, CurrentLevel = 3 };
        foe.ResetPartyStats();
        foe.RefreshChecksum();
        foe.PartyBytes(encrypted: true).CopyTo(ewram, 0x24744);
        BinaryPrimitives.WriteUInt32LittleEndian(iwram.AsSpan(0x22C4), 0x08038421);
        var memory = new CompositeGameMemory([new ByteArrayGameMemory(0x02000000, ewram), new ByteArrayGameMemory(0x03000000, iwram)]);

        var wild = LiveEncounterReader.Read(memory, map)!;
        Assert.Equal((true, true), (wild.InBattle, wild.Wild));
        Assert.Equal((263, "Zigzagoon", 3, true), (wild.Foe!.Species, wild.Foe.SpeciesName, wild.Foe.Level, wild.Foe.Shiny));

        BinaryPrimitives.WriteUInt32LittleEndian(ewram.AsSpan(0x22FEC), 8);   // gBattleTypeFlags: trainer
        var trainer = LiveEncounterReader.Read(memory, map)!;
        Assert.Equal((true, false, null), (trainer.InBattle, trainer.Wild, trainer.Foe));

        BinaryPrimitives.WriteUInt32LittleEndian(iwram.AsSpan(0x22C4), 0x08000001); // the overworld loop
        BinaryPrimitives.WriteUInt32LittleEndian(ewram.AsSpan(0x22FEC), 0);
        var idle = LiveEncounterReader.Read(memory, map)!;
        Assert.Equal((false, false, null), (idle.InBattle, idle.Wild, idle.Foe));
    }

    [Fact]
    public void ALayoutThatCannotBeReadGivesNull()
    {
        var map = LiveMap.All.Single(m => m.Id == "pokeemerald");
        Assert.Null(LiveEncounterReader.Read(new ByteArrayGameMemory(0xC000, new byte[16]), map));
        Assert.Null(LiveEncounterReader.Read(new ByteArrayGameMemory(0xC000, new byte[16]), LiveMap.All.Single(m => m.Id == "pokeplatinum")));
    }

    [Fact]
    public void PartyMembersKnowWhetherTheyAreShiny()
    {
        var pk1 = new PK1 { Species = 25, CurrentLevel = 5 };
        pk1.Data[0x1B] = 0x2A;
        pk1.Data[0x1C] = 0xAA;
        Assert.True(LiveGameReader.Decode(1, pk1.Data.ToArray()).Shiny);
        pk1.Data[0x1B] = 0x0A;
        Assert.False(LiveGameReader.Decode(1, pk1.Data.ToArray()).Shiny);

        var pk2 = new PK2 { Species = 152, CurrentLevel = 5 };
        pk2.Data[0x15] = 0xFA;
        pk2.Data[0x16] = 0xAA;
        Assert.True(LiveGameReader.Decode(2, pk2.Data.ToArray()).Shiny);
        pk2.Data[0x16] = 0xAB;
        Assert.False(LiveGameReader.Decode(2, pk2.Data.ToArray()).Shiny);

        var pk3 = new PK3 { Species = 252, PID = 0x00050000, TID16 = 5, SID16 = 0, CurrentLevel = 5 };
        pk3.ResetPartyStats();
        pk3.RefreshChecksum();
        Assert.True(LiveGameReader.Decode(3, pk3.PartyBytes(encrypted: true)).Shiny);
        pk3.PID = 0x00500000;
        pk3.RefreshChecksum();
        Assert.False(LiveGameReader.Decode(3, pk3.PartyBytes(encrypted: true)).Shiny);
    }

    // ---- tracker ----

    private static LiveFoe Foe(int species = 16, string name = "Pidgey", int level = 5, bool shiny = false) => new(species, name, level, shiny);

    private static LiveEncounterSnapshot Wild(LiveFoe foe) => new(true, true, foe);

    private static readonly LiveEncounterSnapshot Idle = new(false, false, null);

    private static ShinyHuntTracker Tracker(int target = 0, string name = "", int confirm = 2) =>
        new(new ShinyHuntState { GameId = "test", TargetSpecies = target, TargetName = name, Mode = target == 0 ? "Any" : "Lock" }, 3, confirm);

    private static List<ShinyEvent> Run(ShinyHuntTracker t, params LiveEncounterSnapshot?[] reads) =>
        [.. reads.SelectMany(r => t.Update(r, null))];

    [Fact]
    public void AWildBattleCountsOnceAfterTwoMatchingReads()
    {
        var t = Tracker();
        var events = Run(t, Idle, Idle, Wild(Foe()), Wild(Foe()), Wild(Foe()), Wild(Foe()));
        Assert.Equal([ShinyEventKind.Encounter], events.Select(e => e.Kind));
        Assert.Equal(1, t.State.Count);
    }

    [Fact]
    public void OneReadIsNotEnoughAndAChangingFoeDoesNotCount()
    {
        var t = Tracker();
        Assert.Empty(Run(t, Idle, Idle, Wild(Foe())));
        Assert.Equal(0, t.State.Count);
        Assert.Empty(Run(t, Wild(Foe(19, "Rattata"))));   // a different foe restarts the confirmation
        Assert.Equal(0, t.State.Count);
        Assert.Single(Run(t, Wild(Foe(19, "Rattata"))));
        Assert.Equal(1, t.State.Count);
    }

    [Fact]
    public void EachBattleCountsAfterTheGameWentBackToTheOverworld()
    {
        var t = Tracker();
        Run(t, Idle, Idle, Wild(Foe()), Wild(Foe()), Idle, Idle, Wild(Foe(19, "Rattata")), Wild(Foe(19, "Rattata")), Idle, Idle, Wild(Foe()), Wild(Foe()));
        Assert.Equal(3, t.State.Count);
    }

    [Fact]
    public void ABriefBlankReadInsideABattleDoesNotCountItTwice()
    {
        var t = Tracker();
        Run(t, Idle, Idle, Wild(Foe()), Wild(Foe()), Idle, Wild(Foe()), Wild(Foe()));
        Assert.Equal(1, t.State.Count);
    }

    [Fact]
    public void ATrainerBattleIsNeverCounted()
    {
        var t = Tracker();
        Run(t, Idle, Idle, new LiveEncounterSnapshot(true, false, null), new LiveEncounterSnapshot(true, false, null), new LiveEncounterSnapshot(true, false, null));
        Assert.Equal(0, t.State.Count);
    }

    [Fact]
    public void AHuntTurnedOnMidBattleWaitsForTheNextBattle()
    {
        var t = Tracker();
        Run(t, Wild(Foe()), Wild(Foe()), Wild(Foe()));
        Assert.Equal(0, t.State.Count);
        Run(t, Idle, Idle, Wild(Foe()), Wild(Foe()));
        Assert.Equal(1, t.State.Count);
    }

    [Fact]
    public void LockCountsOnlyTheTargetSpeciesButFlagsAnyShiny()
    {
        var t = Tracker(16, "Pidgey");
        var events = Run(t, Idle, Idle, Wild(Foe(19, "Rattata")), Wild(Foe(19, "Rattata")), Idle, Idle, Wild(Foe(19, "Rattata", 4, shiny: true)), Wild(Foe(19, "Rattata", 4, shiny: true)), Idle, Idle, Wild(Foe()), Wild(Foe()));
        Assert.Equal(1, t.State.Count);                   // only the Pidgey
        Assert.Equal(0, t.State.ShinyFound);              // the shiny Rattata is not the target
        Assert.Equal([ShinyEventKind.ShinyFoe, ShinyEventKind.Encounter], events.Select(e => e.Kind));
        Assert.Equal(19, events[0].Species);
    }

    [Fact]
    public void AShinyTargetIsFoundAndCounted()
    {
        var t = Tracker();
        var events = Run(t, Idle, Idle, Wild(Foe(shiny: true)), Wild(Foe(shiny: true)));
        Assert.Equal([ShinyEventKind.Encounter, ShinyEventKind.ShinyFoe], events.Select(e => e.Kind));
        Assert.Equal((1, 1), (t.State.Count, t.State.ShinyFound));
    }

    [Fact]
    public void TheLastSeenSpeciesIsRememberedForLock()
    {
        var t = Tracker();
        Run(t, Idle, Idle, Wild(Foe(19, "Rattata")), Wild(Foe(19, "Rattata")));
        Assert.Equal((19, "Rattata"), (t.State.LastSeenSpecies, t.State.LastSeenName));
        t.SetTarget(19, "Rattata");
        Assert.Equal(("Lock", 0), (t.State.Mode, t.State.Count));   // a new target starts a fresh count
        t.SetTarget(0, "");
        Assert.Equal("Any", t.State.Mode);
    }

    [Fact]
    public void SwitchingTargetsNeverWipesACountAndComesBackWithIt()
    {
        var t = Tracker(16, "Pidgey");
        t.State.Count = 500;
        t.State.ShinyFound = 1;
        t.SetTarget(0, "");                       // Lock Pidgey -> Any (the Off -> Any path of V14-8 M2)
        Assert.Equal((0, 0), (t.State.Count, t.State.ShinyFound));
        t.State.Count = 7;
        t.SetTarget(16, "Pidgey");                // back to Pidgey: its 500 returns, the Any count of 7 is kept aside
        Assert.Equal((500, 1), (t.State.Count, t.State.ShinyFound));
        t.SetTarget(0, "");
        Assert.Equal(7, t.State.Count);
        var json = System.Text.Json.JsonSerializer.Serialize(t.State);
        Assert.Equal(500, System.Text.Json.JsonSerializer.Deserialize<ShinyHuntState>(json)!.StashedCounts[16]);
    }

    [Fact]
    public void ResetZeroesTheCountAndKeepsTheTarget()
    {
        var t = Tracker(16, "Pidgey");
        Run(t, Idle, Idle, Wild(Foe()), Wild(Foe()));
        Assert.Equal(1, t.State.Count);
        t.Reset(new DateTimeOffset(2026, 10, 1, 6, 0, 0, TimeSpan.Zero));
        Assert.Equal((0, 0, 16), (t.State.Count, t.State.ShinyFound, t.State.TargetSpecies));
        Assert.StartsWith("2026-10-01T06:00:00", t.State.Started, StringComparison.Ordinal);
        Assert.True(t.Dirty);
    }

    private static LiveSnapshot Party(params bool[] shinies) =>
        new("test", [.. shinies.Select((s, i) => new LivePartyMon(25, "Pikachu", 5 + i, 10, 10, [84], ["Thunder Shock"], s))], 0, 0, 0, 0, 1);

    [Fact]
    public void ANewShinyInThePartyIsAnnouncedButOnesAlreadyOwnedAreNot()
    {
        var t = Tracker();
        Assert.Empty(t.Update(null, Party(true)));                 // baseline: already owned
        Assert.Empty(t.Update(null, Party(true)));
        Assert.Empty(t.Update(null, Party(true, false)));          // a normal mon joins
        Assert.Empty(t.Update(null, Party(true, true)));           // first read of the rise
        var events = t.Update(null, Party(true, true)).ToList();   // confirmed
        Assert.Equal([ShinyEventKind.ShinyParty], events.Select(e => e.Kind));
        Assert.Empty(t.Update(null, Party(true, true)));           // only once
        Assert.Empty(t.Update(null, Party(false, true)));          // losing one is not news
    }

    [Fact]
    public void AShinyLoadedWithTheSaveIsNotNewsEvenAfterAnEmptyPartyRead()
    {
        var t = Tracker();
        Assert.Empty(t.Update(null, Party()));                     // boot: the save is not loaded yet
        Assert.Empty(t.Update(null, Party(true, false)));          // CONTINUE: the whole party appears at once
        Assert.Empty(t.Update(null, Party(true, false)));
        Assert.Empty(t.Update(null, Party()));                     // back at the title screen
        Assert.Empty(t.Update(null, Party(true)));
        Assert.Empty(t.Update(null, Party(true)));
    }

    [Fact]
    public void TheShinyPartyMemberIsMarkedInThePanelRows()
    {
        var rows = LivePanelModel.Rows(Party(true, false), 3)!;
        Assert.True(rows[0].Shiny);
        Assert.False(rows[1].Shiny);
    }

    [Fact]
    public void AGarbledPartyReadDoesNotAnnounceAShiny()
    {
        var t = Tracker();
        t.Update(null, Party(false));
        Assert.Empty(t.Update(null, Party(true)));                 // a single read
        Assert.Empty(t.Update(null, Party(false)));                // gone again
        Assert.Empty(t.Update(null, Party(true)));
    }

    // ---- store ----

    [Fact]
    public void TheHuntSurvivesARestart()
    {
        var store = new ShinyHuntStore(root);
        var state = new ShinyHuntState { GameId = "pokered-Red", Mode = "Lock", TargetSpecies = 16, TargetName = "Pidgey", Count = 321, ShinyFound = 1, LastSeenSpecies = 19, LastSeenName = "Rattata", Started = "2026-10-01T06:00:00.0000000+10:00" };
        store.Save(state);
        var read = new ShinyHuntStore(root).Read("pokered-Red")!;
        Assert.Equal((321, 1, 16, "Pidgey", "Lock"), (read.Count, read.ShinyFound, read.TargetSpecies, read.TargetName, read.Mode));
        Assert.Equal((19, "Rattata"), (read.LastSeenSpecies, read.LastSeenName));
        Assert.Null(store.Read("another-game"));
        Assert.StartsWith(Path.Combine(root, "shiny"), store.PathFor("pokered-Red"), StringComparison.Ordinal);
    }

    [Fact]
    public void ADamagedHuntFileIsMovedAsideAndReadsAsNone()
    {
        var store = new ShinyHuntStore(root);
        Directory.CreateDirectory(store.FolderPath);
        File.WriteAllText(store.PathFor("g"), "{ not json");
        var moved = new List<string>();
        Assert.Null(store.Read("g", moved.Add));
        Assert.Single(moved);
        Assert.False(File.Exists(store.PathFor("g")));
    }

    // ---- pause menu and panel ----

    [Fact]
    public void ThePauseMenuGetsShinyHuntRowsAfterTheNuzlockeRows()
    {
        var shiny = new ShinyHuntSetting();
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), nuzlocke: new NuzlockeSetting(), shiny: shiny);
        var labels = menu.Labels();
        Assert.Equal(["Resume", "Save state: Quick", "Load state: Quick", "Fast-forward: 2x", "Screenshot", "Party panel: Off", "Nuzlocke: Off", "End run", "Shiny hunt: Off", "Reset hunt", "Quick reset: Off", "Back to library"], labels);
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed()).Labels(), l => l.Contains("hunt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TheShinyHuntRowStepsOffAnyLockAndReportsTheChange()
    {
        var shiny = new ShinyHuntSetting();
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), nuzlocke: new NuzlockeSetting(), shiny: shiny);
        for (var i = 0; i < 8; i++)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuRow.ShinyHunt, menu.Selected);
        Assert.Equal(MenuAction.ShinyHuntChanged, menu.Handle(MenuInput.Right));
        Assert.Equal("Any species", shiny.Label);
        shiny.LockName = "Pidgey";
        Assert.Equal(MenuAction.ShinyHuntChanged, menu.Handle(MenuInput.Accept));
        Assert.Equal("Lock Pidgey", shiny.Label);
        Assert.Equal(MenuAction.ShinyHuntChanged, menu.Handle(MenuInput.Right));
        Assert.Equal(("Off", false), (shiny.Label, shiny.Active));
        Assert.Equal(MenuAction.ShinyHuntChanged, menu.Handle(MenuInput.Left));
        Assert.Equal("Lock Pidgey", shiny.Label);
    }

    [Fact]
    public void ResetHuntNeedsASecondPressAndMovingAwayCancelsIt()
    {
        var shiny = new ShinyHuntSetting("Any");
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), nuzlocke: new NuzlockeSetting(), shiny: shiny);
        for (var i = 0; i < 9; i++)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuRow.ResetHunt, menu.Selected);
        Assert.Equal(MenuAction.None, menu.Handle(MenuInput.Accept));
        Assert.Equal("Reset hunt: press again to zero", menu.Labels()[9]);
        menu.Handle(MenuInput.Up);
        Assert.Equal("Reset hunt", menu.Labels()[9]);
        menu.Handle(MenuInput.Down);
        Assert.Equal(MenuAction.None, menu.Handle(MenuInput.Accept));
        Assert.Equal(MenuAction.ShinyHuntReset, menu.Handle(MenuInput.Accept));
        Assert.Equal("Reset hunt", menu.Labels()[9]);
    }

    [Fact]
    public void QuickResetRowSitsAfterResetHuntIsOffByDefaultAndToggles()
    {
        var shiny = new ShinyHuntSetting("Any");
        var menu = new PauseMenu(new PlaySpeed(), livePanel: new LivePanelSetting(), nuzlocke: new NuzlockeSetting(), shiny: shiny);
        for (var i = 0; i < 10; i++)
        {
            menu.Handle(MenuInput.Down);
        }

        Assert.Equal(MenuRow.QuickReset, menu.Selected);
        Assert.Equal("Quick reset: Off", menu.Labels()[10]);
        Assert.Equal(MenuAction.QuickResetChanged, menu.Handle(MenuInput.Accept));
        Assert.True(shiny.QuickReset);
        Assert.Equal("Quick reset: On", menu.Labels()[10]);
        Assert.Equal(MenuAction.QuickResetChanged, menu.Handle(MenuInput.Left));
        Assert.False(shiny.QuickReset);
        Assert.DoesNotContain(new PauseMenu(new PlaySpeed()).Labels(), l => l.StartsWith("Quick reset", StringComparison.Ordinal));
    }

    [Fact]
    public void EachQuickResetAddsOneToTheCountAndKeepsTheModeTargetAndShinyFound()
    {
        var state = new ShinyHuntState { Mode = "Lock", TargetSpecies = 25, TargetName = "Pikachu", Count = 4, ShinyFound = 1 };
        var tracker = new ShinyHuntTracker(state, 1);
        tracker.MarkSaved();
        tracker.AddResetAttempt();
        tracker.AddResetAttempt();
        Assert.Equal((6, 1, 25, "Lock"), (state.Count, state.ShinyFound, state.TargetSpecies, state.Mode));
        Assert.True(tracker.Dirty);
        Assert.Null(tracker.CurrentFoe);
    }

    [Fact]
    public void OnlyF12IsTheQuickResetKeyAndTheSettingSurvivesARestart()
    {
        Assert.True(PlayerShortcuts.QuickResets(PlayerShortcuts.ScancodeF12));
        Assert.False(PlayerShortcuts.QuickResets(PlayerShortcuts.ScancodeF11));
        var root = Path.Combine(Path.GetTempPath(), "tg-qr-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new PlayerSettingsStore(root);
            Assert.False(store.ReadQuickReset());
            store.SaveLivePanel(true);
            store.SaveQuickReset(true);
            Assert.True(new PlayerSettingsStore(root).ReadQuickReset());
            Assert.True(new PlayerSettingsStore(root).ReadLivePanel());
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [Fact]
    public void ThePanelLineShowsTheTargetCountAndOdds()
    {
        var state = new ShinyHuntState { Count = 37, ShinyFound = 0 };
        Assert.Equal("Hunt: any 37 (1/8192)", ShinyHuntPanelModel.Line(state, 3));
        state.TargetSpecies = 16;
        state.TargetName = "Pidgey";
        Assert.Equal("Hunt: Pidgey 37 (1/8192)", ShinyHuntPanelModel.Line(state, 1));
        state.TargetName = "Bellsprout";
        Assert.True(ShinyHuntPanelModel.Line(state, 3).Length <= 29);
        Assert.Equal("Chance so far 0.45%  Found 0", ShinyHuntPanelModel.Detail(state, 3));
    }
}
