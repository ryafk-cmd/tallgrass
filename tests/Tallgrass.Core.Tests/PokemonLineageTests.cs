using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public class PokemonLineageTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T1 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T2 = new(2026, 11, 3, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T3 = new(2026, 11, 4, 16, 0, 0, TimeSpan.Zero);

    private static readonly Func<bool> NotRunning = () => false;

    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-lineage-").FullName;

    private string Library => Path.Combine(root, "library");

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static PK3 MakeGen3(ushort species, GameVersion version = GameVersion.E, uint pid = 0xCAFEBABE, ushort tid = 54321, ushort sid = 11111, byte level = 15)
    {
        var pk = new PK3
        {
            Species = species,
            CurrentLevel = level,
            MetLevel = 5,
            PID = pid,
            Version = version,
            OriginalTrainerName = "MAY",
            TID16 = tid,
            SID16 = sid,
            Language = (int)LanguageID.English,
        };
        pk.SetMoves([33, 55, 0, 0]); // Tackle, Water Gun (no HMs)
        pk.HealPP();
        pk.ClearNickname();
        pk.ResetPartyStats();
        return pk;
    }

    private static SAV3E SyntheticEmerald()
    {
        var data = new byte[0x20000];
        for (ushort s = 0; s < 14; s++)
        {
            var offset = s * 0x1000;
            BitConverter.TryWriteBytes(data.AsSpan(offset + 0xFF4, 2), s);
            BitConverter.TryWriteBytes(data.AsSpan(offset + 0xFF8, 4), 0x08012025u);
            BitConverter.TryWriteBytes(data.AsSpan(offset + 0xFFC, 4), 1u);
        }

        return new SAV3E(data);
    }

    private static SAV4Pt SyntheticPlatinum() => new(new byte[0x80000]);

    private static string WriteSave(string romPath, SaveFile sav)
    {
        var path = LibrarySavePaths.BatterySavePath(romPath);
        File.WriteAllBytes(path, sav.Write().ToArray());
        return path;
    }

    private static Func<byte[], SaveFile?> LoaderFor(Dictionary<int, Func<byte[], SaveFile>> byLength) =>
        bytes => byLength.TryGetValue(bytes.Length, out var make) ? make(bytes) : SaveUtil.TryGetSaveFile(bytes, out var sav) ? sav : null;

    [Fact]
    public void MatchKeySurvivesEvolutionAndCrossGenConversion()
    {
        var mudkip3 = MakeGen3(258, GameVersion.E, pid: 0x11223344, tid: 12345, sid: 6789);
        var key3 = PokemonLineage.MatchKey(mudkip3);

        var pk4 = mudkip3.ConvertToPK4();
        pk4.Species = 260; // Evolved into Swampert in Platinum
        pk4.CurrentLevel = 42;
        pk4.SetNickname("SKIPPER");
        var key4 = PokemonLineage.MatchKey(pk4);

        var pk5 = pk4.ConvertToPK5();
        pk5.CurrentLevel = 65;
        var key5 = PokemonLineage.MatchKey(pk5);

        Assert.Equal(key3, key4);
        Assert.Equal(key4, key5);
        Assert.Equal((ushort)258, PokemonLineage.EvolutionFamilyRoot(258)); // Mudkip
        Assert.Equal((ushort)258, PokemonLineage.EvolutionFamilyRoot(259)); // Marshtomp
        Assert.Equal((ushort)258, PokemonLineage.EvolutionFamilyRoot(260)); // Swampert
        Assert.Equal((ushort)239, PokemonLineage.EvolutionFamilyRoot(125)); // Electabuzz -> Elekid
        Assert.Equal((ushort)239, PokemonLineage.EvolutionFamilyRoot(466)); // Electivire -> Elekid

        var differentPid = MakeGen3(258, GameVersion.E, pid: 0x99887766, tid: 12345, sid: 6789);
        Assert.NotEqual(key3, PokemonLineage.MatchKey(differentPid));
    }

    [Fact]
    public void ChampionRibbonsMapToRegionalChampionTitles()
    {
        var emeraldMon = MakeGen3(260, GameVersion.E);
        emeraldMon.RibbonChampionG3 = true;
        Assert.Equal([("Hoenn Champion", 3)], PokemonLineage.ChampionTitles(emeraldMon));

        var fireRedMon = MakeGen3(6, GameVersion.FR);
        fireRedMon.RibbonChampionG3 = true;
        Assert.Equal([("Kanto Champion", 3)], PokemonLineage.ChampionTitles(fireRedMon));

        var pk4 = emeraldMon.ConvertToPK4();
        pk4.RibbonChampionSinnoh = true;
        pk4.RibbonLegend = true;
        Assert.Equal(
            [("Hoenn Champion", 3), ("Sinnoh Champion", 4), ("Johto Legend", 4)],
            PokemonLineage.ChampionTitles(pk4));
    }

    [Fact]
    public void FullGen3ToVaultToGen4EvolutionToGen5Continuity()
    {
        var emeraldRom = VaultTests.Import(root, "POKEMON EMERALD");
        var platinumRom = VaultTests.Import(root, "POKEMON PLATINUM");
        var black2Rom = VaultTests.Import(root, "POKEMON BLACK 2");

        var mudkip = MakeGen3(258, GameVersion.E, level: 36);
        mudkip.RibbonChampionG3 = true;

        var sav3 = SyntheticEmerald();
        sav3.SetBoxSlotAtIndex(mudkip, 0, 0);
        var sav4 = SyntheticPlatinum();
        var sav5 = new SAV5B2W2 { Version = GameVersion.B2 };

        WriteSave(emeraldRom, sav3);
        WriteSave(platinumRom, sav4);
        WriteSave(black2Rom, sav5);

        // Distinguish saves by byte length (SAV3E = 128 KB, SAV4Pt = 512 KB, SAV5B2W2 = 512 KB).
        Func<byte[], SaveFile?> load3 = b => new SAV3E(b);
        Func<byte[], SaveFile?> load4 = b => new SAV4Pt(b);
        Func<byte[], SaveFile?> load5 = b => new SAV5B2W2(b);

        // 1. Deposit Mudkip from Emerald into the Vault.
        var dep1 = VaultService.Deposit(Library, emeraldRom, 0, 0, T0, load3, gameRunning: NotRunning);
        Assert.True(dep1.Ok, dep1.Message);
        Assert.NotNull(dep1.Entry?.Journey);
        Assert.Equal("Emerald (Hoenn Champion) → Vault", PokemonLineage.FormatJourney(dep1.Entry!));
        Assert.Equal("", PokemonLineage.FormatBadge(dep1.Entry!));

        // 2. Withdraw Mudkip from Vault into Platinum (Pal Park Gen 3 -> Gen 4).
        var wd = VaultService.Withdraw(Library, dep1.Entry!.Id, platinumRom, 0, 0, load4, gameRunning: NotRunning);
        Assert.True(wd.Ok, wd.Message);
        Assert.NotNull(wd.Entry?.Journey);
        Assert.Equal("Emerald (Hoenn Champion) → Vault → Platinum", PokemonLineage.FormatJourney(wd.Entry!));
        Assert.Equal("2 generations", PokemonLineage.FormatBadge(wd.Entry!));

        // 3. Evolve Mudkip into Swampert in Platinum and win the Sinnoh League.
        var ptBytes = File.ReadAllBytes(LibrarySavePaths.BatterySavePath(platinumRom));
        var ptSav = new SAV4Pt(ptBytes);
        var swampert = (PK4)ptSav.GetBoxSlotAtIndex(0, 0);
        Assert.Equal(258, swampert.Species);
        swampert.Species = 260; // Swampert
        swampert.CurrentLevel = 58;
        swampert.ClearNickname();
        swampert.RibbonChampionSinnoh = true;
        swampert.ResetPartyStats();
        ptSav.SetBoxSlotAtIndex(swampert, 0, 0);
        WriteSave(platinumRom, ptSav);

        // 4. Poke Transfer Swampert directly from Platinum to Black 2 (Gen 4 -> Gen 5).
        //    Pass a loader that distinguishes SAV4Pt vs SAV5B2 by checking the save's Gen 5 footer/size or first matching file bytes.
        var ptSavePath = LibrarySavePaths.BatterySavePath(platinumRom);
        var b2SavePath = LibrarySavePaths.BatterySavePath(black2Rom);
        Func<byte[], SaveFile?> load45 = b =>
        {
            if (b.AsSpan().SequenceEqual(File.ReadAllBytes(ptSavePath)))
            {
                return new SAV4Pt(b);
            }

            if (b.AsSpan().SequenceEqual(File.ReadAllBytes(b2SavePath)))
            {
                return new SAV5B2W2(b);
            }

            // During WriteSave read-back, check PKHeX's SaveUtil or try SAV4Pt/SAV5B2W2 checksums.
            var s4 = new SAV4Pt((byte[])b.Clone());
            if (s4.ChecksumsValid && s4.GetBoxSlotAtIndex(0, 0).Species == 0)
            {
                return s4;
            }

            return new SAV5B2W2(b);
        };

        var transfer = GameTransfer.Run(GameTransferKind.PokeTransfer, Library, platinumRom, 0, 0, black2Rom, 0, 0, T2, load45, gameRunning: NotRunning);
        Assert.True(transfer.Ok, transfer.Message);
        Assert.True(transfer.Verified);

        // Persisted lineage in LineageStore already holds all 3 generations even while Swampert is in Black 2!
        var b2Sav = new SAV5B2W2(File.ReadAllBytes(b2SavePath));
        var swampert5 = b2Sav.GetBoxSlotAtIndex(0, 0);
        Assert.Equal(260, swampert5.Species);

        var persisted = PokemonLineage.HistoryFor(Library, swampert5);
        Assert.Equal(3, PokemonLineage.GenerationCount(persisted));
        Assert.Equal(3, PokemonLineage.GameCount(persisted));
        Assert.Equal("Emerald (Hoenn Champion) → Vault → Platinum (Sinnoh Champion) → Black 2", PokemonLineage.FormatJourney(persisted));

        // 5. Deposit Swampert from Black 2 back into the Vault and check Journal summary.
        var dep2 = VaultService.Deposit(Library, black2Rom, 0, 0, T3, load5, gameRunning: NotRunning);
        Assert.True(dep2.Ok, dep2.Message);
        Assert.NotNull(dep2.Entry?.Journey);
        Assert.Equal("Emerald (Hoenn Champion) → Vault → Platinum (Sinnoh Champion) → Black 2 → Vault", PokemonLineage.FormatJourney(dep2.Entry!));
        Assert.Equal("3 generations", PokemonLineage.FormatBadge(dep2.Entry!));

        var summary = PokemonLineage.SummarizeLibrary(Library);
        Assert.Equal(1, summary.MultiGenerationCount);
        Assert.Equal(3, summary.MaxGenerations);
        var traveler = Assert.Single(summary.Travelers);
        Assert.Equal(dep2.Entry!.Id, traveler.EntryId);
        Assert.Equal("Swampert", traveler.SpeciesName);
        Assert.Equal(3, traveler.GenerationCount);
        Assert.Equal("3 generations", traveler.BadgeText);
        Assert.Contains("Emerald (Hoenn Champion)", traveler.JourneyText);
        Assert.Contains("Platinum (Sinnoh Champion)", traveler.JourneyText);
        Assert.Contains("Black 2", traveler.JourneyText);
    }

    [Fact]
    public void LegacyVaultIndexWithoutJourneyLoadsCleanlyAndFormatsOriginGracefully()
    {
        var store = new VaultStore(Library);
        Directory.CreateDirectory(store.FolderPath);

        // Write a real .pk3 file so VaultService.List keeps the entry.
        var pk = MakeGen3(252, GameVersion.E, level: 12);
        var pkBytes = new byte[pk.SIZE_PARTY];
        pk.WriteDecryptedDataParty(pkBytes);
        File.WriteAllBytes(Path.Combine(store.FolderPath, "legacy01.pk3"), pkBytes);

        // Write a legacy v4 VersionedJson vault index with NO "Journey" property at all.
        const string legacyJson = """
            {
              "schemaVersion": 4,
              "data": {
                "Entries": [
                  {
                    "Id": "legacy01",
                    "FileName": "legacy01.pk3",
                    "Species": 252,
                    "SpeciesName": "Treecko",
                    "Nickname": "",
                    "Level": 12,
                    "OriginalTrainer": "MAY",
                    "TrainerId": 54321,
                    "Moves": [33, 55, 0, 0],
                    "Generation": 3,
                    "Format": "pk3",
                    "IsShiny": false,
                    "FromGame": "POKEMON_EMERALD",
                    "DepositedAt": "2026-10-01T00:00:00.0000000+00:00",
                    "Legal": true,
                    "LegalityNote": "legal",
                    "CopiedFrom": "",
                    "Starred": false
                  }
                ]
              }
            }
            """;
        File.WriteAllText(store.IndexPath, legacyJson);

        var entries = VaultService.List(Library, repair: false);
        var entry = Assert.Single(entries);
        Assert.Null(entry.Journey);
        Assert.Equal(1, PokemonLineage.GenerationCount(entry));
        Assert.Equal(1, PokemonLineage.GameCount(entry));
        Assert.Equal("", PokemonLineage.FormatBadge(entry));
        Assert.Equal("Emerald → Vault", PokemonLineage.FormatJourney(entry));
        Assert.Empty(PokemonLineage.CrossGenTravelers(entries));
    }

    [Fact]
    public void DirectPalParkTransferHasNoPhantomVaultStop()
    {
        var fromRom = VaultTests.Import(root, "POKEMON EMERALD");
        var toRom = VaultTests.Import(root, "POKEMON PLATINUM");

        var treecko = MakeGen3(252, GameVersion.E, level: 18);
        treecko.RibbonChampionG3 = true;

        var sav3 = SyntheticEmerald();
        sav3.SetBoxSlotAtIndex(treecko, 0, 0);
        var sav4 = SyntheticPlatinum();
        WriteSave(fromRom, sav3);
        WriteSave(toRom, sav4);

        var load = LoaderFor(new Dictionary<int, Func<byte[], SaveFile>>
        {
            [sav3.Data.Length] = b => new SAV3E(b),
            [sav4.Data.Length] = b => new SAV4Pt(b),
        });

        var result = GameTransfer.Run(GameTransferKind.PalPark, Library, fromRom, 0, 0, toRom, 0, 0, T1, load, gameRunning: NotRunning);
        Assert.True(result.Ok, result.Message);

        var landed = new SAV4Pt(File.ReadAllBytes(LibrarySavePaths.BatterySavePath(toRom))).GetBoxSlotAtIndex(0, 0);
        var history = PokemonLineage.HistoryFor(Library, landed);
        Assert.DoesNotContain(history, h => h.Kind == LineageHopKind.VaultDeposit);
        Assert.Equal("Emerald (Hoenn Champion) → Platinum", PokemonLineage.FormatJourney(history));
    }

    [Fact]
    public void VaultEditorSaveCopyPreservesJourney()
    {
        var emeraldRom = VaultTests.Import(root, "POKEMON EMERALD");
        var mudkip = MakeGen3(258, GameVersion.E, level: 20);
        mudkip.RibbonChampionG3 = true;
        var sav3 = SyntheticEmerald();
        sav3.SetBoxSlotAtIndex(mudkip, 0, 0);
        WriteSave(emeraldRom, sav3);

        var dep = VaultService.Deposit(Library, emeraldRom, 0, 0, T0, b => new SAV3E(b), gameRunning: NotRunning);
        Assert.True(dep.Ok, dep.Message);

        var copy = VaultEditor.SaveCopy(Library, dep.Entry!.Id, new VaultEditRequest(Nickname: "MUDDY"), T1);
        Assert.True(copy.Ok, copy.Message);
        Assert.NotNull(copy.Entry?.Journey);
        Assert.Equal(PokemonLineage.FormatJourney(dep.Entry!), PokemonLineage.FormatJourney(copy.Entry!));
    }

    [Fact]
    public void SummarizeVaultOrdersTravelersByGenerationSpanThenGameCount()
    {
        var singleGen = new VaultEntry
        {
            Id = "one",
            Species = 25,
            SpeciesName = "Pikachu",
            Level = 10,
            Generation = 3,
            FromGame = "POKEMON_EMERALD",
            Journey = [new LineageHop("Emerald", 3, LineageHopKind.Origin, ""), new LineageHop("Emerald", 3, LineageHopKind.VaultDeposit, "")],
        };
        var twoGameSameGen = new VaultEntry
        {
            Id = "two-game",
            Species = 252,
            SpeciesName = "Treecko",
            Level = 22,
            Generation = 3,
            FromGame = "POKEMON_RUBY",
            Journey =
            [
                new LineageHop("Ruby", 3, LineageHopKind.Origin, ""),
                new LineageHop("Emerald", 3, LineageHopKind.VaultWithdraw, ""),
                new LineageHop("Emerald", 3, LineageHopKind.VaultDeposit, ""),
            ],
        };
        var threeGen = new VaultEntry
        {
            Id = "three-gen",
            Species = 260,
            SpeciesName = "Swampert",
            Level = 65,
            Generation = 5,
            FromGame = "POKEMON_BLACK_2",
            Journey =
            [
                new LineageHop("Emerald", 3, LineageHopKind.Origin, ""),
                new LineageHop("Emerald", 3, LineageHopKind.Champion, "", "Hoenn Champion"),
                new LineageHop("Platinum", 4, LineageHopKind.PalPark, ""),
                new LineageHop("Black 2", 5, LineageHopKind.PokeTransfer, ""),
            ],
        };

        var summary = PokemonLineage.SummarizeVault([singleGen, twoGameSameGen, threeGen]);
        Assert.Equal(1, summary.MultiGenerationCount);
        Assert.Equal(3, summary.MaxGenerations);
        Assert.Equal(2, summary.Travelers.Count);
        Assert.Equal("three-gen", summary.Travelers[0].EntryId);
        Assert.Equal("3 generations", summary.Travelers[0].BadgeText);
        Assert.Equal("two-game", summary.Travelers[1].EntryId);
        Assert.Equal("2 games", summary.Travelers[1].BadgeText);
    }
}
