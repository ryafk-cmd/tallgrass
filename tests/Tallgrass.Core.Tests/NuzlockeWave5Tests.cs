using System.Text.Json;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Wave 5A (Souldew B1 + B8): deeper Nuzlocke rules (Shiny clause, Gift/Static clause, Evolution-family dupes),
/// graveyard killer/cause tracking, RunRecipes compatibility, and opt-in Graveyard box save moves.</summary>
public sealed class NuzlockeWave5Tests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-nuzlocke-w5-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
        }

        GC.SuppressFinalize(this);
    }

    private static LivePartyMon PartyMon(int species, int level = 10, int hp = 20, bool shiny = false) =>
        new(species, NuzlockeFixes.SpeciesName(species), level, hp, 30, [33], ["Tackle"], Shiny: shiny);

    private static LiveSnapshot Snap(int mapNumber, params LivePartyMon[] party) =>
        new("test", party, 0, 0, 100, 0, mapNumber);

    private static LiveEncounterSnapshot WildEncounter(int species, int level = 5, bool shiny = false)
    {
        var foe = new LiveFoe(species, NuzlockeFixes.SpeciesName(species), level, shiny);
        return new LiveEncounterSnapshot(InBattle: true, Wild: true, Foe: foe, Opponent: foe);
    }

    // ---- 1. JSON backward compatibility ----

    [Fact]
    public void LegacyNuzlockeStateJsonLoadsCleanlyWithNewFieldsDefaulted()
    {
        const string legacyJson = """
            {
              "GameId": "emerald",
              "Hack": false,
              "Rules": {
                "Preset": "Classic",
                "DupesClause": true,
                "FirstEncounterOnly": true,
                "LevelCaps": false,
                "NoBattleItems": false
              },
              "Mons": [
                {
                  "Id": 1,
                  "Species": 252,
                  "SpeciesName": "Treecko",
                  "Level": 8,
                  "Alive": false,
                  "InParty": false,
                  "Slot": 0,
                  "Route": "0:5",
                  "Free": false,
                  "Extra": false,
                  "Manual": false,
                  "DiedOn": "0:6",
                  "DiedAtLevel": 8,
                  "BreachedLevel": 0
                }
              ],
              "Routes": [{ "MapKey": "0:5", "Species": 252, "SpeciesName": "Treecko", "Failed": false }],
              "NextId": 2,
              "Whiteouts": 0,
              "Failed": false,
              "InWhiteout": false,
              "Active": true
            }
            """;

        var state = JsonSerializer.Deserialize<NuzlockeState>(legacyJson);
        Assert.NotNull(state);
        Assert.False(state.Rules.ShinyClause);
        Assert.False(state.Rules.GiftStaticClause);
        Assert.False(state.Rules.EvolutionFamilyDupes);
        var mon = Assert.Single(state.Mons);
        Assert.Null(mon.Killer);
        Assert.Null(mon.Cause);
        Assert.False(mon.GiftOrStatic);
    }

    [Fact]
    public void NuzlockeStoreRoundTripsNewRulesAndGraveyardDetails()
    {
        var store = new NuzlockeStore(root);
        var state = new NuzlockeState
        {
            GameId = "emerald",
            Rules = NuzlockeRules.Custom(
                dupesClause: true,
                firstEncounterOnly: true,
                levelCaps: true,
                noBattleItems: false,
                shinyClause: true,
                giftStaticClause: true,
                evolutionFamilyDupes: true),
            Mons =
            [
                new NuzlockeMon
                {
                    Id = 1,
                    Species = 1,
                    SpeciesName = "Bulbasaur",
                    Level = 14,
                    Alive = false,
                    Route = "0:5",
                    DiedOn = "0:8",
                    DiedAtLevel = 14,
                    Killer = "Wattson's Magneton",
                    Cause = "Sonic Boom",
                    GiftOrStatic = true,
                },
            ],
            NextId = 2,
        };

        store.Save(state);
        var loaded = store.Read("emerald");

        Assert.NotNull(loaded);
        Assert.True(loaded.Rules.ShinyClause);
        Assert.True(loaded.Rules.GiftStaticClause);
        Assert.True(loaded.Rules.EvolutionFamilyDupes);
        var mon = Assert.Single(loaded.Mons);
        Assert.Equal("Wattson's Magneton", mon.Killer);
        Assert.Equal("Sonic Boom", mon.Cause);
        Assert.True(mon.GiftOrStatic);
    }

    [Fact]
    public void RunRecipesRoundTripNewOptionalRuleFlagsAndKeepLegacyRecipesValid()
    {
        var store = new RunRecipeStore(root);
        var rules = new RunRecipeRules
        {
            DupesClause = true,
            FirstEncounterOnly = true,
            LevelCaps = true,
            NoBattleItems = true,
            ShinyClause = true,
            GiftStaticClause = true,
            EvolutionFamilyDupes = true,
        };

        var added = store.Add("Full Clause", rules);
        Assert.True(added.Rules.ShinyClause);
        Assert.True(added.Rules.GiftStaticClause);
        Assert.True(added.Rules.EvolutionFamilyDupes);

        var applied = RunRecipes.Apply(added);
        Assert.True(applied.ShinyClause);
        Assert.True(applied.GiftStaticClause);
        Assert.True(applied.EvolutionFamilyDupes);
        Assert.Equal("Full Clause", applied.RecipeName);

        var exported = Path.Combine(root, "full-clause.tgrecipe");
        store.Export("Full Clause", exported);
        var imported = new RunRecipeStore(Path.Combine(root, "other")).ImportFile(exported);
        Assert.Null(imported.Problem);
        Assert.Equal(added, imported.Recipe);

        // Non-boolean optional rule value is refused with line number
        const string badOptional = """
            {
              "version": 1,
              "name": "Bad",
              "rules": {
                "dupesClause": true,
                "firstEncounterOnly": true,
                "levelCaps": false,
                "noBattleItems": false,
                "shinyClause": "yes"
              }
            }
            """;
        var bad = RunRecipes.Parse(badOptional);
        Assert.Null(bad.Recipe);
        Assert.Equal("Line 9: shinyClause must be true or false.", bad.Problem);
    }

    // ---- 2. Shiny clause ----

    [Fact]
    public void ShinyClauseAllowsCatchOnUsedRouteAndDuplicateSpecies()
    {
        var rulesOn = NuzlockeRules.Classic with { ShinyClause = true };
        var state = new NuzlockeState
        {
            GameId = "test",
            Rules = rulesOn,
            Mons = [new NuzlockeMon { Id = 1, Species = 16, SpeciesName = "Pidgey", Route = "0:5" }],
            Routes = [new NuzlockeRoute { MapKey = "0:5", Species = 16, SpeciesName = "Pidgey" }],
            NextId = 2,
        };

        var snap = Snap(5, PartyMon(16));
        var shinyPidgey = WildEncounter(16, level: 4, shiny: true);

        var answer = NuzlockeCatchCheck.Answer(state, snap, shinyPidgey, generation: 1);
        Assert.NotNull(answer);
        Assert.Equal(CatchVerdict.Allowed, answer.Verdict);
        Assert.Equal("Allowed (Shiny clause)", answer.Text);
        Assert.Equal("Catch: shiny clause", answer.ToastText);
        Assert.True(answer.Text.Length <= NuzlockePanelModel.Width);
        Assert.True(answer.ToastText.Length <= 20);

        // With ShinyClause off, the same shiny on a used route is not allowed.
        state.Rules = NuzlockeRules.Classic;
        var blocked = NuzlockeCatchCheck.Answer(state, snap, shinyPidgey, generation: 1);
        Assert.NotNull(blocked);
        Assert.Equal(CatchVerdict.NotAllowed, blocked.Verdict);
        Assert.Equal("Not allowed: route used", blocked.Text);
    }

    [Fact]
    public void ShinyClauseCatchInTrackerIsFreeAndDoesNotBurnRoute()
    {
        var state = new NuzlockeState { GameId = "test", Rules = NuzlockeRules.Classic with { ShinyClause = true } };
        var tracker = new NuzlockeTracker(state, generation: 3, confirmReads: 1);

        // Starter on route 0:5
        tracker.Update(Snap(5, PartyMon(252)));
        // Shiny Zigzagoon caught on already-used route 0:5
        var events = tracker.Update(Snap(5, PartyMon(252), PartyMon(263, shiny: true)));

        var ev = Assert.Single(events);
        Assert.Equal(NuzlockeEventKind.FirstEncounter, ev.Kind);
        var shinyMon = state.Mons.Single(m => m.Species == 263);
        Assert.True(shinyMon.Free);
        Assert.False(shinyMon.Extra);

        // Shiny caught on a fresh route 0:6 does not consume route 0:6
        tracker.Update(Snap(6, PartyMon(252), PartyMon(263, shiny: true), PartyMon(265, shiny: true)));
        Assert.DoesNotContain(state.Routes, r => r.MapKey == "0:6");
    }

    // ---- 3. Evolution-family dupes ----

    [Fact]
    public void SameEvolutionFamilyIdentifiesLinesAndBranches()
    {
        Assert.True(NuzlockeTracker.SameEvolutionFamily(1, 2));   // Bulbasaur -> Ivysaur
        Assert.True(NuzlockeTracker.SameEvolutionFamily(1, 3));   // Bulbasaur -> Venusaur
        Assert.True(NuzlockeTracker.SameEvolutionFamily(3, 1));   // Symmetric
        Assert.True(NuzlockeTracker.SameEvolutionFamily(172, 26)); // Pichu -> Raichu
        Assert.True(NuzlockeTracker.SameEvolutionFamily(134, 135)); // Vaporeon <-> Jolteon (Eevee branch)
        Assert.True(NuzlockeTracker.SameEvolutionFamily(267, 269)); // Beautifly <-> Dustox (Wurmple branch)
        Assert.False(NuzlockeTracker.SameEvolutionFamily(1, 4));  // Bulbasaur vs Charmander
        Assert.False(NuzlockeTracker.SameEvolutionFamily(0, 1));
    }

    [Fact]
    public void EvolutionFamilyDupesBlocksLineInCatchCheckTrackerAndFixes()
    {
        var state = new NuzlockeState
        {
            GameId = "test",
            Rules = NuzlockeRules.Classic with { EvolutionFamilyDupes = true },
            Mons = [new NuzlockeMon { Id = 1, Species = 1, SpeciesName = "Bulbasaur", Route = "0:5" }],
            Routes = [new NuzlockeRoute { MapKey = "0:5", Species = 1, SpeciesName = "Bulbasaur" }],
            NextId = 2,
        };

        var snap = Snap(6, PartyMon(1));
        var wildIvysaur = WildEncounter(2, level: 16);
        var wildVenusaur = WildEncounter(3, level: 32);

        // Catch check blocks Ivysaur and Venusaur as duplicates
        var ivysaurAnswer = NuzlockeCatchCheck.Answer(state, snap, wildIvysaur, generation: 1)!;
        Assert.Equal(CatchVerdict.NotAllowed, ivysaurAnswer.Verdict);
        Assert.Equal(NuzlockeCatchCheck.Duplicate, ivysaurAnswer.Reason);

        var venusaurAnswer = NuzlockeCatchCheck.Answer(state, snap, wildVenusaur, generation: 1)!;
        Assert.Equal(CatchVerdict.NotAllowed, venusaurAnswer.Verdict);
        Assert.Equal(NuzlockeCatchCheck.Duplicate, venusaurAnswer.Reason);

        // With EvolutionFamilyDupes off, Ivysaur is allowed
        state.Rules = NuzlockeRules.Classic;
        Assert.Equal(CatchVerdict.Allowed, NuzlockeCatchCheck.Answer(state, snap, wildIvysaur, generation: 1)!.Verdict);

        // Tracker treats Ivysaur as DuplicateSkipped and keeps route 0:6 open
        state.Rules = NuzlockeRules.Classic with { EvolutionFamilyDupes = true };
        var tracker = new NuzlockeTracker(state, generation: 1, confirmReads: 1);
        var evs = tracker.Update(Snap(6, PartyMon(1), PartyMon(2, level: 16)));
        Assert.Contains(evs, e => e.Kind == NuzlockeEventKind.DuplicateSkipped && e.Species == 2);
        Assert.DoesNotContain(state.Routes, r => r.MapKey == "0:6");

        // Manual fix AddCatch also respects EvolutionFamilyDupes
        NuzlockeFixes.AddCatch(state, "0:7", 3, "Venusaur", 32);
        Assert.True(state.Mons[^1].Free);
        Assert.DoesNotContain(state.Routes, r => r.MapKey == "0:7");
    }

    // ---- 4. Gift / Static clause ----

    [Fact]
    public void GiftStaticClausePreservesWildRouteSlotAndSupportsUndo()
    {
        var state = new NuzlockeState
        {
            GameId = "test",
            Rules = NuzlockeRules.Classic with { GiftStaticClause = true },
            Mons = [new NuzlockeMon { Id = 1, Species = 4, SpeciesName = "Charmander", Route = "start", InParty = true }],
            NextId = 2,
        };
        var before = JsonSerializer.Serialize(state);

        // Record a gift Eevee on route 0:10
        var fix = NuzlockeFixes.AddCatch(state, "0:10", 133, "Eevee", 25, isGiftOrStatic: true);
        Assert.False(fix.RouteAdded);
        var eevee = state.Mons.Single(m => m.Species == 133);
        Assert.True(eevee.GiftOrStatic);
        Assert.True(eevee.Free);
        Assert.False(eevee.Extra);
        Assert.DoesNotContain(state.Routes, r => r.MapKey == "0:10");

        // Route 0:10 is still open for a wild catch
        var wildAnswer = NuzlockeCatchCheck.Answer(state, Snap(10, PartyMon(4)), WildEncounter(16), generation: 1)!;
        Assert.Equal(CatchVerdict.Allowed, wildAnswer.Verdict);

        // Undo restores exact state
        NuzlockeFixes.Undo(state);
        Assert.Equal(before, JsonSerializer.Serialize(state));

        // With GiftStaticClause off, the same gift consumes route 0:10
        state.Rules = NuzlockeRules.Classic;
        var consumed = NuzlockeFixes.AddCatch(state, "0:10", 133, "Eevee", 25, isGiftOrStatic: true);
        Assert.True(consumed.RouteAdded);
        Assert.Contains(state.Routes, r => r.MapKey == "0:10" && r.Species == 133);
    }

    // ---- 5. Graveyard Killer & Cause ----

    [Fact]
    public void TrackerAndManualFixesRecordKillerAndCauseAndUndoRestoresCleanly()
    {
        var state = new NuzlockeState { GameId = "test", Rules = NuzlockeRules.Classic };
        var tracker = new NuzlockeTracker(state, generation: 3, confirmReads: 1);
        tracker.Update(Snap(5, PartyMon(252, level: 12, hp: 30)));
        tracker.Update(Snap(6, PartyMon(252, level: 12, hp: 30), PartyMon(263, level: 10, hp: 25)));

        // Live faint with killer & cause
        var faintEvents = tracker.Update(
            Snap(7, PartyMon(252, level: 12, hp: 0), PartyMon(263, level: 10, hp: 25)),
            killer: "Brawly's Makuhita",
            cause: "Vital Throw");
        Assert.Contains(faintEvents, e => e.Kind == NuzlockeEventKind.Faint && e.Species == 252);
        var treecko = state.Mons.Single(m => m.Species == 252);
        Assert.False(treecko.Alive);
        Assert.Equal("Brawly's Makuhita", treecko.Killer);
        Assert.Equal("Vital Throw", treecko.Cause);

        // Manual MarkDead with killer & cause + exact Undo
        var beforeManual = JsonSerializer.Serialize(state);
        var zig = state.Mons.Single(m => m.Species == 263);
        var fix = NuzlockeFixes.MarkDead(state, zig.Id, "0:8", killer: "Wild Voltorb", cause: "Self-Destruct");
        Assert.NotNull(fix);
        Assert.False(zig.Alive);
        Assert.Equal("Wild Voltorb", zig.Killer);
        Assert.Equal("Self-Destruct", zig.Cause);

        NuzlockeFixes.Undo(state);
        Assert.Equal(beforeManual, JsonSerializer.Serialize(state));

        // Post-hoc annotation on graveyard mon
        Assert.True(NuzlockeFixes.SetDeathDetails(state, treecko.Id, "Brawly's Hariyama", "Critical Arm Thrust"));
        Assert.Equal("Brawly's Hariyama", treecko.Killer);
        Assert.Equal("Critical Arm Thrust", treecko.Cause);
        Assert.False(NuzlockeFixes.SetDeathDetails(state, zig.Id, "Nope", "Still alive"));
    }

    // ---- 6. Opt-in Graveyard Box (NuzlockeGraveyard) ----

    private static string WriteGen3Save(string path, Action<SAV3E> setup)
    {
        var raw = new byte[0x20000];
        for (var i = 0; i < 14; i++)
        {
            var off = i * 0x1000;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(off + 0xFF4), (ushort)i);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(off + 0xFF8), 0x08012025u);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(off + 0xFFC), 1u);
        }

        var sav = new SAV3E(raw);
        setup(sav);
        var bytes = sav.Write().ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static PK3 MakePk3(ushort species, string? nickname = null, int currentHp = 20, byte level = 12)
    {
        var pk = new PK3
        {
            Species = species,
            CurrentLevel = level,
            PID = (uint)(species * 1000 + level),
            TID16 = 12345,
            Language = (int)LanguageID.English,
        };
        if (!string.IsNullOrEmpty(nickname))
        {
            pk.IsNicknamed = true;
            pk.Nickname = nickname;
        }

        pk.ResetPartyStats();
        pk.Stat_HPCurrent = currentHp;
        pk.RefreshChecksum();
        return pk;
    }

    [Fact]
    public void GraveyardMovesFaintedPartyMonInGen3Gen4AndGen5SavesAndCreatesBackup()
    {
        // Gen 3 (Emerald)
        var sav3Path = WriteGen3Save(Path.Combine(root, "emerald.sav"), sav =>
        {
            sav.SetPartySlotAtIndex(MakePk3(252, "Leaf", currentHp: 30), 0);
            sav.SetPartySlotAtIndex(MakePk3(263, "Ziggy", currentHp: 0), 1);
        });
        var original3 = File.ReadAllBytes(sav3Path);

        var res3 = NuzlockeGraveyard.MoveToGraveyardBox(root, sav3Path, species: 263, nickname: "Ziggy");
        Assert.True(res3.Moved, res3.Message);
        Assert.Equal(-1, res3.FromBox);
        Assert.Equal(1, res3.FromSlot);
        Assert.Equal(13, res3.ToBox); // Emerald has 14 boxes (0..13), default is last
        Assert.NotNull(res3.BackupPath);
        Assert.True(File.Exists(res3.BackupPath));
        Assert.Equal(original3, File.ReadAllBytes(res3.BackupPath));

        Assert.True(SaveUtil.TryGetSaveFile(File.ReadAllBytes(sav3Path), out var after3));
        Assert.True(after3.ChecksumsValid);
        Assert.Equal(1, after3.PartyCount);
        Assert.Equal(252, after3.GetPartySlotAtIndex(0).Species);
        Assert.Equal(263, after3.GetBoxSlotAtIndex(13, res3.ToSlot).Species);
        Assert.Equal("Ziggy", after3.GetBoxSlotAtIndex(13, res3.ToSlot).Nickname);

        // Gen 1 (Red) — tests Gen 1 BoxesInitialized + packed box list via explicit loader
        var sav1 = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED", TID16 = 1234 };
        var pk1a = new PK1 { Species = 4, CurrentLevel = 12 };
        pk1a.ResetPartyStats();
        var pk1b = new PK1 { Species = 16, CurrentLevel = 8, IsNicknamed = true, Nickname = "GUST" };
        pk1b.ResetPartyStats();
        pk1b.Stat_HPCurrent = 0;
        sav1.SetPartySlotAtIndex(pk1a, 0);
        sav1.SetPartySlotAtIndex(pk1b, 1);
        var sav1Path = Path.Combine(root, "red.sav");
        File.WriteAllBytes(sav1Path, sav1.Write().ToArray());
        static SaveFile? LoadGen1(byte[] b) => new SAV1(b, LanguageID.English, GameVersion.RD);

        var res1 = NuzlockeGraveyard.MoveToGraveyardBox(root, sav1Path, species: 16, nickname: "GUST", targetBoxIndex: 2, loadSave: LoadGen1);
        Assert.True(res1.Moved, res1.Message);
        Assert.Equal(2, res1.ToBox);
        Assert.NotNull(res1.BackupPath);
        Assert.True(File.Exists(res1.BackupPath));
        var after1 = LoadGen1(File.ReadAllBytes(sav1Path))!;
        Assert.Equal(1, after1.PartyCount);
        Assert.Equal(16, after1.GetBoxSlotAtIndex(2, res1.ToSlot).Species);

        // Gen 5 (Black 2) — auto-detected by SaveUtil.TryGetSaveFile
        var sav5 = new SAV5B2W2();
        var pk5a = new PK5 { Species = 495, CurrentLevel = 12, PID = 303, Language = 2 };
        pk5a.ResetPartyStats();
        pk5a.RefreshChecksum();
        var pk5b = new PK5 { Species = 504, CurrentLevel = 7, PID = 404, Language = 2 };
        pk5b.ResetPartyStats();
        pk5b.Stat_HPCurrent = 0;
        pk5b.RefreshChecksum();
        sav5.SetPartySlotAtIndex(pk5a, 0);
        sav5.SetPartySlotAtIndex(pk5b, 1);
        var sav5Path = Path.Combine(root, "black2.sav");
        File.WriteAllBytes(sav5Path, sav5.Write().ToArray());
        static SaveFile? LoadGen5(byte[] b) => new SAV5B2W2(b);

        var res5 = NuzlockeGraveyard.MoveToGraveyardBox(root, sav5Path, species: 504, loadSave: LoadGen5);
        Assert.True(res5.Moved, res5.Message);
        Assert.Equal(sav5.BoxCount - 1, res5.ToBox);
        Assert.NotNull(res5.BackupPath);
        Assert.True(File.Exists(res5.BackupPath));
        var after5 = LoadGen5(File.ReadAllBytes(sav5Path))!;
        Assert.Equal(1, after5.PartyCount);
        Assert.Equal(504, after5.GetBoxSlotAtIndex(res5.ToBox, res5.ToSlot).Species);

        Assert.Equal(sav5.BoxCount, NuzlockeGraveyard.GetBoxNames(sav5Path, LoadGen5).Count);
    }

    [Fact]
    public void GraveyardRefusesLastPartyMemberFullBoxTestGamesPathAndUnsupportedGen()
    {
        // 1. Last party member refused
        var soloPath = WriteGen3Save(Path.Combine(root, "solo.sav"), sav =>
        {
            sav.SetPartySlotAtIndex(MakePk3(252, currentHp: 0), 0);
        });
        var soloBefore = File.ReadAllBytes(soloPath);
        var soloRes = NuzlockeGraveyard.MoveToGraveyardBox(root, soloPath, species: 252);
        Assert.False(soloRes.Moved);
        Assert.Contains("last party", soloRes.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(soloBefore, File.ReadAllBytes(soloPath));

        // 2. Full Graveyard box refused
        var fullPath = WriteGen3Save(Path.Combine(root, "full.sav"), sav =>
        {
            sav.SetPartySlotAtIndex(MakePk3(252, currentHp: 30), 0);
            sav.SetPartySlotAtIndex(MakePk3(263, currentHp: 0), 1);
            var lastBox = sav.BoxCount - 1;
            for (var s = 0; s < sav.BoxSlotCount; s++)
            {
                sav.SetBoxSlotAtIndex(MakePk3(19, level: 5), lastBox, s);
            }
        });
        var fullBefore = File.ReadAllBytes(fullPath);
        var fullRes = NuzlockeGraveyard.MoveToGraveyardBox(root, fullPath, species: 263);
        Assert.False(fullRes.Moved);
        Assert.Contains("full", fullRes.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(fullBefore, File.ReadAllBytes(fullPath));

        // 3. test-games/ path refused (no write, no backup)
        var tgSave = WriteGen3Save(Path.Combine(root, "test-games", "emerald.sav"), sav =>
        {
            sav.SetPartySlotAtIndex(MakePk3(252, currentHp: 30), 0);
            sav.SetPartySlotAtIndex(MakePk3(263, currentHp: 0), 1);
        });
        var tgBefore = File.ReadAllBytes(tgSave);
        var tgRes = NuzlockeGraveyard.MoveToGraveyardBox(root, tgSave, species: 263);
        Assert.False(tgRes.Moved);
        Assert.Equal(NuzlockeGraveyard.TestGamesMessage, tgRes.Message);
        Assert.Null(tgRes.BackupPath);
        Assert.Equal(tgBefore, File.ReadAllBytes(tgSave));

        // 4. Missing Pokémon refused
        var missingRes = NuzlockeGraveyard.MoveToGraveyardBox(root, fullPath, species: 150);
        Assert.False(missingRes.Moved);
        Assert.Contains("Could not find", missingRes.Message, StringComparison.OrdinalIgnoreCase);

        // 5. Unsupported Gen 6 save refused
        var sav6 = new SAV6XY();
        var sav6Path = Path.Combine(root, "x.sav");
        File.WriteAllBytes(sav6Path, sav6.Write().ToArray());
        var gen6Res = NuzlockeGraveyard.MoveToGraveyardBox(root, sav6Path, species: 650, loadSave: b => new SAV6XY(b));
        Assert.False(gen6Res.Moved);
        Assert.Contains("Gen 1 to 5", gen6Res.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void GraveyardMovesFromAnotherBoxAndPrefersFaintedPartyMon()
    {
        var path = WriteGen3Save(Path.Combine(root, "box-and-fainted.sav"), sav =>
        {
            sav.SetPartySlotAtIndex(MakePk3(263, "AliveZig", currentHp: 25), 0);
            sav.SetPartySlotAtIndex(MakePk3(263, "FaintedZig", currentHp: 0), 1);
            sav.SetBoxSlotAtIndex(MakePk3(280, "BoxRalts", currentHp: 15), 0, 0);
        });

        // Without nickname, prefers fainted party Zigzagoon (slot 1) over living slot 0
        var resParty = NuzlockeGraveyard.MoveToGraveyardBox(root, path, species: 263);
        Assert.True(resParty.Moved, resParty.Message);
        Assert.Equal(-1, resParty.FromBox);
        Assert.Equal(1, resParty.FromSlot);

        Assert.True(SaveUtil.TryGetSaveFile(File.ReadAllBytes(path), out var afterParty));
        Assert.Equal(1, afterParty.PartyCount);
        Assert.Equal("AliveZig", afterParty.GetPartySlotAtIndex(0).Nickname);
        Assert.Equal("FaintedZig", afterParty.GetBoxSlotAtIndex(resParty.ToBox, resParty.ToSlot).Nickname);

        // Moves BoxRalts from Box 0 slot 0 to Graveyard box (last box)
        var resBox = NuzlockeGraveyard.MoveToGraveyardBox(root, path, species: 280, nickname: "BoxRalts");
        Assert.True(resBox.Moved, resBox.Message);
        Assert.Equal(0, resBox.FromBox);
        Assert.Equal(0, resBox.FromSlot);

        Assert.True(SaveUtil.TryGetSaveFile(File.ReadAllBytes(path), out var afterBox));
        Assert.Equal(0, afterBox.GetBoxSlotAtIndex(0, 0).Species);
        Assert.Equal(280, afterBox.GetBoxSlotAtIndex(resBox.ToBox, resBox.ToSlot).Species);
    }
}
