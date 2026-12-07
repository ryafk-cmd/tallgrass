using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V13-5a: 3DS games import into the library like any other system (real per-system layout), with the title,
/// region and generation from the catalogue, the SMDH icon as the tile cover, and Gen 6-7 in the filter facets.</summary>
public sealed class ThreeDsLibraryTests : IDisposable
{
    private const int SmdhSize = 0x36C0;
    private const int TitlesOffset = 8;
    private const int TitleEntrySize = 0x200;
    private const int LargeIconOffset = 0x24C0;

    private readonly string _sourceDir = Directory.CreateTempSubdirectory("tallgrass-3ds-src-").FullName;
    private readonly string _libraryDir = Directory.CreateTempSubdirectory("tallgrass-3ds-lib-").FullName;

    public void Dispose()
    {
        Directory.Delete(_sourceDir, recursive: true);
        Directory.Delete(_libraryDir, recursive: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>A synthetic NCSD: partition 0's NCCH (product code at 0x150) with an ExeFS whose only file is a full SMDH
    /// (English title, a non-blank large icon).</summary>
    private static byte[] BuildNcsd(string productCode, string title)
    {
        var smdh = new byte[SmdhSize];
        "SMDH"u8.CopyTo(smdh);
        Encoding.Unicode.GetBytes(title).CopyTo(smdh, TitlesOffset + (SmdhInfo.EnglishLanguageIndex * TitleEntrySize));
        for (var i = 0; i < 0x1200; i++)
        {
            smdh[LargeIconOffset + i] = (byte)(i * 7 + 1);
        }

        const int ncchOffset = 0x4000;
        const int exeFsOffset = ncchOffset + 0x1000;
        const int iconFileStart = exeFsOffset + 0x200;
        var img = new byte[iconFileStart + smdh.Length];
        "NCSD"u8.CopyTo(img.AsSpan(0x100));
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(0x120), ncchOffset / 0x200);
        "NCCH"u8.CopyTo(img.AsSpan(ncchOffset + 0x100));
        Encoding.ASCII.GetBytes(productCode).CopyTo(img, ncchOffset + 0x150);
        img[ncchOffset + 0x18F] = 0x04; // V200-15: NoCrypto, a decrypted dump (an encrypted one is refused at import)
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(ncchOffset + 0x1A0), (exeFsOffset - ncchOffset) / 0x200);
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(ncchOffset + 0x1A4), (uint)((0x200 + smdh.Length + 0x1FF) / 0x200));
        "icon"u8.CopyTo(img.AsSpan(exeFsOffset));
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(exeFsOffset + 8), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(exeFsOffset + 12), (uint)smdh.Length);
        smdh.CopyTo(img, iconFileStart);
        return img;
    }

    private string WriteGame(string fileName, string productCode, string title)
    {
        var path = Path.Combine(_sourceDir, fileName);
        File.WriteAllBytes(path, BuildNcsd(productCode, title));
        return path;
    }

    [Fact]
    public void ARealLayoutImportGivesTheCatalogueTitleRegionAndGeneration()
    {
        var sun = WriteGame("Pokemon Sun.3ds", "CTR-P-BNDA", "Pokémon Sun");
        var xy = WriteGame("Pokemon X.cci", "CTR-P-EKJA", "Pokémon X");

        var summary = LibraryImportBatch.Run(_libraryDir, [sun, xy]);

        Assert.Equal(2, summary.Imported.Count);
        Assert.Equal(0, summary.NotSupported);
        var manifest = new LibraryImporter(_libraryDir).ReadManifest();
        var s = Assert.Single(manifest, e => e.Title == "Pokémon Sun");
        Assert.Equal((GameSystem.Nintendo3DS, "USA", 7, false), (s.System, s.Region, s.Generation, s.IsHack));
        Assert.Equal("BNDA", s.GameCode);
        Assert.True(File.Exists(Path.Combine(_libraryDir, s.LibraryFileName)));
        Assert.StartsWith("Nintendo3DS", s.LibraryFileName, StringComparison.Ordinal);
        var x = Assert.Single(manifest, e => e.Title == "Pokémon X");
        Assert.Equal(6, x.Generation);
    }

    [Fact]
    public void AZippedDumpImportsToo()
    {
        var game = WriteGame("Pokemon Moon.3ds", "CTR-P-BNEA", "Pokémon Moon");
        var zip = Path.Combine(_sourceDir, "Pokemon Moon (USA).zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            z.CreateEntryFromFile(game, "Pokemon Moon.3ds");
        }

        var summary = LibraryImportBatch.Run(_libraryDir, [zip]);

        var entry = Assert.Single(summary.Imported);
        Assert.Equal((GameSystem.Nintendo3DS, "Pokémon Moon", 7), (entry.System, entry.Title, entry.Generation));
        Assert.EndsWith(".3ds", entry.LibraryFileName, StringComparison.Ordinal); // unpacked at import (V13-5b)
    }

    [Fact]
    public void AZippedDumpIsUnpackedIntoTheLibraryOnceWithNothingLeftOver()
    {
        var game = WriteGame("Pokemon Moon.3ds", "CTR-P-BNEA", "Pokémon Moon");
        var zip = Path.Combine(_sourceDir, "Pokemon Moon (USA).zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            z.CreateEntryFromFile(game, "Pokemon Moon.3ds");
        }

        var first = LibraryImportBatch.Run(_libraryDir, [zip]);

        var entry = Assert.Single(first.Imported);
        var stored = Path.Combine(_libraryDir, entry.LibraryFileName);
        Assert.Equal(File.ReadAllBytes(game), File.ReadAllBytes(stored)); // a bare game the core plays in place
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(game))), entry.Sha256);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(stored)!, "*.part"));
        Assert.Equal("Pokemon Moon (USA).zip", entry.SourceFileName);

        // The same game again, as the zip or as the bare file, is already there and adds no second copy.
        var second = LibraryImportBatch.Run(_libraryDir, [zip, game]);
        Assert.Empty(second.Imported);
        Assert.Equal(2, second.AlreadyThere);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(stored)!));
    }

    private static string WritePack(string romPath, byte[] main)
    {
        var pack = ThreeDsSaveSync.PackPath(romPath);
        using var z = ZipFile.Open(pack, ZipArchiveMode.Create);
        using var s = z.CreateEntry("Nintendo 3DS/00000000000000000000000000000000/00000000000000000000000000000000/title/00040000/00164800/data/00000001/main").Open();
        s.Write(main);
        return pack;
    }

    [Fact]
    public void ThreeDsProgressAndSummaryReadTheThreeDsavePackNotADotSav()
    {
        var rom = Path.Combine(_libraryDir, "Nintendo3DS", "Pokemon Sun.3ds");
        Directory.CreateDirectory(Path.GetDirectoryName(rom)!);
        File.WriteAllBytes(rom, [1]);

        Assert.False(SaveFileState.HasProgress(GameSystem.Nintendo3DS, rom)); // no pack yet
        WritePack(rom, new byte[4096]);
        Assert.False(SaveFileState.HasProgress(GameSystem.Nintendo3DS, rom)); // a blank formatted card is not progress
        File.Delete(ThreeDsSaveSync.PackPath(rom));
        var main = new byte[4096];
        main[100] = 7;
        WritePack(rom, main);
        Assert.True(SaveFileState.HasProgress(GameSystem.Nintendo3DS, rom));

        File.WriteAllBytes(LibrarySavePaths.BatterySavePath(rom), [1, 2, 3]); // a stray .sav must not count for 3DS
        File.Delete(ThreeDsSaveSync.PackPath(rom));
        Assert.False(SaveFileState.HasProgress(GameSystem.Nintendo3DS, rom));
        Assert.True(SaveFileState.HasProgress(GameSystem.GameBoy, rom));

        File.WriteAllBytes(ThreeDsSaveSync.PackPath(rom), [1, 2, 3]); // not a zip: never throws
        Assert.False(SaveFileState.HasProgress(GameSystem.Nintendo3DS, rom));
        Assert.Null(SaveSummaryReader.ReadLibrarySave(GameSystem.Nintendo3DS, rom));
    }

    [Fact]
    public void ABareCiaIsNotSupportedBecauseTheCoreOnlyLoadsNcsdAndNcch()
    {
        var cia = Path.Combine(_sourceDir, "game.cia");
        File.WriteAllBytes(cia, new byte[0x400]);

        var summary = LibraryImportBatch.Run(_libraryDir, [cia]);

        Assert.Empty(summary.Imported);
        Assert.Equal(1, summary.NotSupported);
        Assert.Contains("Nintendo 3DS", summary.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void AZipHoldingOnlyACiaIsNotSupportedNotFailed()
    {
        var zip = Path.Combine(_sourceDir, "cia only.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            z.CreateEntry("game.cia").Open().Write(new byte[0x400]);
        }

        var summary = LibraryImportBatch.Run(_libraryDir, [zip]);

        Assert.Empty(summary.Imported);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(1, summary.NotSupported);
    }

    [Fact]
    public void AnOrphanedPartFileFromAKilledImportIsSweptOnlyWhenOld()
    {
        var dir = Path.Combine(_libraryDir, "Nintendo3DS");
        Directory.CreateDirectory(dir);
        var old = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".part");
        var fresh = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".part");
        var other = Path.Combine(dir, "mine.part");
        foreach (var f in new[] { old, fresh, other })
        {
            File.WriteAllBytes(f, [1]);
        }

        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-1));
        File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddHours(-1));

        LibraryImporter.SweepStaleParts(dir);

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh)); // could belong to a running import
        Assert.True(File.Exists(other)); // not ours
    }

    [Fact]
    public void AnUnknownProductCodeStillImportsWithTheSmdhTitle()
    {
        var game = WriteGame("Homebrew.3ds", "CTR-P-ZZZZ", "Some Game");

        var entry = Assert.Single(LibraryImportBatch.Run(_libraryDir, [game]).Imported);

        Assert.Equal((GameSystem.Nintendo3DS, "Some Game", 0), (entry.System, entry.Title, entry.Generation));
    }

    [Fact]
    public void TheFilterFacetsListGenerationsSixAndSeven()
    {
        LibraryImportBatch.Run(_libraryDir, [
            WriteGame("a.3ds", "CTR-P-BNDA", "Pokémon Sun"),
            WriteGame("b.3ds", "CTR-P-ECRA", "Pokémon Omega Ruby")]);

        var facets = LibraryFacets.From(new LibraryImporter(_libraryDir).ReadManifest());

        Assert.Equal([6, 7], facets.Generations);
        Assert.Equal([GameSystem.Nintendo3DS], facets.Systems);
        Assert.Contains("USA", facets.Regions);
    }

    [Fact]
    public void TheTileCoverIsTheGamesOwnSmdhIcon()
    {
        var game = WriteGame("Pokemon Sun.3ds", "CTR-P-BNDA", "Pokémon Sun");

        var png = ThreeDsCover.TryComposePng(game);

        Assert.NotNull(png);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);
        Assert.Null(ThreeDsCover.TryComposePng(Path.Combine(_sourceDir, "missing.3ds")));
        var notThreeDs = Path.Combine(_sourceDir, "x.3ds");
        File.WriteAllBytes(notThreeDs, new byte[100]);
        Assert.Null(ThreeDsCover.TryComposePng(notThreeDs));
    }

    [Fact]
    public void EveryCatalogueThreeDsCodeIsUniqueAndGenerationSixOrSeven()
    {
        var entries = Catalogue.Entries.Where(e => e.System == GameSystem.Nintendo3DS).ToList();

        Assert.Equal(16, entries.Count);
        Assert.All(entries, e => Assert.InRange(e.Generation, 6, 7));
        Assert.Equal(entries.Count, entries.SelectMany(e => e.GameCodes).Distinct().Count());
    }
}
