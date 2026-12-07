using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace Tallgrass.Core.Tests;

public class LibraryImporterTests : IDisposable
{
    private readonly string _sourceDir = Directory.CreateTempSubdirectory("tallgrass-src-").FullName;
    private readonly string _libraryDir = Directory.CreateTempSubdirectory("tallgrass-lib-").FullName;

    public void Dispose()
    {
        Directory.Delete(_sourceDir, recursive: true);
        Directory.Delete(_libraryDir, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string WriteGbRom(string fileName, string title)
    {
        var h = new byte[0x8000];
        Encoding.ASCII.GetBytes(title).CopyTo(h, 0x134);
        h[0x104] = 0xCE; h[0x105] = 0xED; h[0x106] = 0x66; h[0x107] = 0x66; // Nintendo logo start
        var path = Path.Combine(_sourceDir, fileName);
        File.WriteAllBytes(path, h);
        return path;
    }

    private string WriteGbaRom(string fileName, string gameCode)
    {
        var h = new byte[0x8000];
        Encoding.ASCII.GetBytes("POKEMON EMER").CopyTo(h, 0xA0);
        Encoding.ASCII.GetBytes(gameCode).CopyTo(h, 0xAC);
        h[0xB2] = 0x96;
        var path = Path.Combine(_sourceDir, fileName);
        File.WriteAllBytes(path, h);
        return path;
    }

    private string WriteNdsRom(string fileName, string title, string gameCode)
    {
        var h = new byte[0x8000];
        Encoding.ASCII.GetBytes(title).CopyTo(h, 0x00);
        Encoding.ASCII.GetBytes(gameCode).CopyTo(h, 0x0C);
        h[0x15C] = 0x56; h[0x15D] = 0xCF; // logo CRC (RomInfo.Identify's NDS check)
        var path = Path.Combine(_sourceDir, fileName);
        File.WriteAllBytes(path, h);
        return path;
    }

    [Fact]
    public void ImportsGbRomWithAnUnverifiedHashAsAHackTitledFromItsFileName()
    {
        // Task V1-15: a header title alone ("POKEMON RED") is not enough - most ROM hacks keep the base game's
        // header unchanged too, so only a whole-file hash that matches a real dump (KnownDumps) earns the
        // catalogue title. This synthetic file's bytes don't match any real dump, so it's treated the same way
        // an actual hack would be: titled from its file name, marked IsHack.
        var source = WriteGbRom("red.gb", "POKEMON RED");
        var importer = new LibraryImporter(_libraryDir);

        var result = importer.Import(source, _ => false);

        Assert.Equal(ImportStatus.Imported, result.Status);
        Assert.NotNull(result.Entry);
        Assert.Equal("red", result.Entry!.Title);
        Assert.True(result.Entry.IsHack);
        Assert.Equal(GameSystem.GameBoy, result.Entry.System);
        Assert.True(File.Exists(Path.Combine(_libraryDir, result.Entry.LibraryFileName)));
        Assert.True(File.Exists(source)); // declined removal
        Assert.False(result.OriginalRemoved);
    }

    [Fact]
    public void ImportsGbaRomWithAnUnverifiedHashAsAHackTitledFromItsFileName()
    {
        var source = WriteGbaRom("emerald.gba", "BPEE");
        var importer = new LibraryImporter(_libraryDir);

        var result = importer.Import(source, _ => false);

        Assert.Equal(ImportStatus.Imported, result.Status);
        Assert.Equal("emerald", result.Entry!.Title);
        Assert.True(result.Entry.IsHack);
        Assert.Equal("", result.Entry.Region);
        Assert.Equal(0, result.Entry.Generation);
    }

    [Fact]
    public void ImportsNdsRomAndMatchesCatalogueByGameCode()
    {
        // Same "does the whole pipeline agree" check ImportsGbaRomAndMatchesCatalogueByGameCode already
        // does, for the DS path this queue built since (2.1's NdsHeaderInfo, 2.2's Gen 4-5 catalogue) —
        // no test had run a real .nds file through LibraryImporter end to end before this (task 2.9).
        var source = WriteNdsRom("diamond.nds", "POKEMON D", "ADAE");
        var importer = new LibraryImporter(_libraryDir);

        var result = importer.Import(source, _ => false);

        Assert.Equal(ImportStatus.Imported, result.Status);
        Assert.NotNull(result.Entry);
        Assert.Equal(GameSystem.NintendoDS, result.Entry!.System);
        Assert.Equal("Pokémon Diamond Version", result.Entry.Title);
        Assert.Equal("USA", result.Entry.Region);
        Assert.Equal(4, result.Entry.Generation);
        Assert.True(File.Exists(Path.Combine(_libraryDir, result.Entry.LibraryFileName)));
    }

    [Fact]
    public void RemovesOriginalOnlyWhenConfirmed()
    {
        var source = WriteGbRom("blue.gb", "POKEMON BLUE");
        var importer = new LibraryImporter(_libraryDir);

        var result = importer.Import(source, _ => true);

        Assert.True(result.OriginalRemoved);
        Assert.False(File.Exists(source));
    }

    [Fact]
    public void UnidentifiedFileIsNotCopied()
    {
        var path = Path.Combine(_sourceDir, "not-a-rom.bin");
        File.WriteAllBytes(path, new byte[16]);
        var importer = new LibraryImporter(_libraryDir);

        var result = importer.Import(path, _ => true);

        Assert.Equal(ImportStatus.Unidentified, result.Status);
        Assert.Null(result.Entry);
        Assert.True(File.Exists(path)); // never touched
        Assert.False(Directory.Exists(Path.Combine(_libraryDir, "Unknown")));
    }

    [Fact]
    public void CorruptedCopyIsRemovedAndNeverOfferedForRemoval()
    {
        var source = WriteGbRom("yellow.gb", "POKEMON YELLOW");
        var offered = false;
        var importer = new CorruptingLibraryImporter(_libraryDir);

        var result = importer.Import(source, _ => { offered = true; return true; });

        Assert.Equal(ImportStatus.CorruptedCopy, result.Status);
        Assert.Null(result.Entry);
        Assert.False(offered); // removal was never even asked about
        Assert.True(File.Exists(source)); // original untouched
        Assert.Empty(Directory.GetFiles(Path.Combine(_libraryDir, "GameBoy"))); // bad copy cleaned up
    }

    [Fact]
    public void SecondImportOfSameNameGetsAUniqueFileNameAndBothAreListed()
    {
        var first = WriteGbRom("red.gb", "POKEMON RED");
        var second = Path.Combine(_sourceDir, "sub", "red.gb");
        Directory.CreateDirectory(Path.GetDirectoryName(second)!);
        File.Copy(first, second);
        var importer = new LibraryImporter(_libraryDir);

        importer.Import(first, _ => false);
        importer.Import(second, _ => false);

        var manifest = importer.ReadManifest();
        Assert.Equal(2, manifest.Count);
        Assert.Equal(2, manifest.Select(e => e.LibraryFileName).Distinct().Count());
    }

    // Task V1-15's schema v2 -> v3 migration step: re-titles existing entries with the same rule a fresh import
    // now uses. Real hash literals below (computed directly from test-games, see KnownDumpsTests) prove the
    // production migration path, without needing test-games itself at test time.
    private static JsonObject Entry(int system, string sha256, string sourceFileName, string title = "old title") =>
        new()
        {
            ["System"] = system,
            ["Title"] = title,
            ["GameCode"] = "",
            ["Region"] = "",
            ["Generation"] = 0,
            ["LibraryFileName"] = "GameBoyColor/" + sourceFileName,
            ["Sha256"] = sha256,
            ["ImportedAtUtc"] = DateTimeOffset.UtcNow.ToString("O"),
            ["SourceFileName"] = sourceFileName,
        };

    [Fact]
    public void MigrationRetitlesAKnownDumpAndClearsTheHackFlag()
    {
        var array = new JsonArray { Entry((int)GameSystem.GameBoyColor, "FDCC3C8C43813CF8731FC037D2A6D191BAC75439C34B24BA1C27526E6ACDC8A2", "crystal.gbc") };

        var migrated = (JsonArray)LibraryImporter.MigrateEntryTitles(array)!;

        var entry = migrated[0]!.AsObject();
        Assert.Equal("Pokémon Crystal Version (Rev 1)", entry["Title"]!.GetValue<string>());
        Assert.Equal("USA/Europe", entry["Region"]!.GetValue<string>());
        Assert.Equal(2, entry["Generation"]!.GetValue<int>());
        Assert.False(entry["IsHack"]!.GetValue<bool>());
    }

    [Fact]
    public void MigrationRetitlesAHackFromItsFileNameAndSetsTheHackFlag()
    {
        // "Pokemon Ambrosia (2.9.0)" is a real hacks.json name (RH-1); its hash is not a KnownDumps entry, same
        // as any other hack built on an unmodified Crystal header.
        var array = new JsonArray { Entry((int)GameSystem.GameBoyColor, "DEADBEEF00000000000000000000000000000000000000000000000000BEEF", "Pokémon Ambrosia (2.9.0).gbc", title: "Pokémon Crystal Version") };

        var migrated = (JsonArray)LibraryImporter.MigrateEntryTitles(array)!;

        var entry = migrated[0]!.AsObject();
        Assert.Equal("Pokémon Ambrosia (2.9.0)", entry["Title"]!.GetValue<string>());
        Assert.True(entry["IsHack"]!.GetValue<bool>());
    }

    [Fact]
    public void MigrationLeavesNonLibraryShapesAlone()
    {
        // history.json (SaveVersion entries) and controllers.json (an object, not an array) must survive
        // untouched: the same migrations dictionary runs against every manifest kind (VersionedJson.Current is
        // one shared constant), so this step has to recognise "not my shape" and no-op safely.
        var history = new JsonArray { new JsonObject { ["FileName"] = "quick.state", ["SavedAtUtc"] = DateTimeOffset.UtcNow.ToString("O"), ["Sha256"] = "abc", ["SizeBytes"] = 123 } };
        var controllers = new JsonObject { ["pad1|GameBoy"] = new JsonObject() };

        var migratedHistory = LibraryImporter.MigrateEntryTitles(history);
        var migratedControllers = LibraryImporter.MigrateEntryTitles(controllers);

        Assert.Equal(history.ToJsonString(), migratedHistory!.ToJsonString());
        Assert.Equal(controllers.ToJsonString(), migratedControllers!.ToJsonString());
    }

    [Fact]
    public void MigrationLeavesDsAnd3DsEntriesAlone()
    {
        var array = new JsonArray { Entry((int)GameSystem.NintendoDS, "not-a-real-hash", "diamond.nds", title: "Pokémon Diamond Version") };

        var migrated = (JsonArray)LibraryImporter.MigrateEntryTitles(array)!;

        Assert.Equal("Pokémon Diamond Version", migrated[0]!["Title"]!.GetValue<string>());
        Assert.Null(migrated[0]!["IsHack"]);
    }

    // Task D1-11: a zip's own hash is never a KnownDumps hash, so zip imports were all marked hacks with raw file names.
    private string ZipOf(string romPath, string zipName)
    {
        var zipPath = Path.Combine(_sourceDir, zipName);
        using (var zip = System.IO.Compression.ZipFile.Open(zipPath, System.IO.Compression.ZipArchiveMode.Create))
        {
            System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, romPath, Path.GetFileName(romPath));
        }

        return zipPath;
    }

    [Fact]
    public void ContentHashOfAZipIsTheHashOfTheRomInside()
    {
        var rom = WriteGbRom("red.gb", "POKEMON RED");
        var zip = ZipOf(rom, "red.zip");

        Assert.Equal(RomInfo.ContentSha256(rom), RomInfo.ContentSha256(zip));
        Assert.NotEqual(RomInfo.ContentSha256(rom), Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(zip))));
    }

    [Fact]
    public void ImportingAZipOfAKnownDumpGivesTheCleanTitleAndNoHackFlag()
    {
        var rom = WriteGbRom("Pokemon - Red Version (USA, Europe) (SGB Enhanced).gb", "POKEMON RED");
        var zip = ZipOf(rom, "Pokemon - Red Version (USA, Europe) (SGB Enhanced).zip");
        var romHash = RomInfo.ContentSha256(rom)!;
        var importer = new KnownDumpImporter(_libraryDir, romHash);

        var entry = importer.Import(zip, _ => false).Entry!;

        Assert.Equal("Pokémon Red Version", entry.Title);
        Assert.Equal("USA/Europe", entry.Region);
        Assert.False(entry.IsHack);
        Assert.NotEqual(romHash, entry.Sha256); // the stored file is the zip; saves and dedup stay keyed by its hash
    }

    [Fact]
    public void ImportingAHackTitlesItWithAccentAndUnbracketedVersion()
    {
        var rom = WriteGbRom("Pokémon Ambrosia (2.9.0).gbc", "POKEMON CRYSTAL");
        var importer = new LibraryImporter(_libraryDir);

        var entry = importer.Import(rom, _ => false).Entry!;

        Assert.Equal("Pokémon Ambrosia 2.9.0", entry.Title);
        Assert.True(entry.IsHack);
    }

    [Fact]
    public void RetitleFromRomContentFixesAZipImportedOfficialDumpAndNamesAHack()
    {
        var official = WriteGbRom("Pokemon - Red Version (USA, Europe) (SGB Enhanced).gb", "POKEMON RED");
        var hack = WriteGbRom("Pokémon Ambrosia (2.9.0).gb", "POKEMON HACK");
        var gameDir = Path.Combine(_libraryDir, "GameBoy");
        Directory.CreateDirectory(gameDir);
        File.Move(ZipOf(official, "official.zip"), Path.Combine(gameDir, "official.zip"));
        File.Copy(hack, Path.Combine(gameDir, "Pokemon Ambrosia (2.9.0).gb"));
        var officialHash = RomInfo.ContentSha256(official)!;
        var array = new JsonArray
        {
            Entry((int)GameSystem.GameBoy, "ZIPHASH", "official.zip", title: "Pokemon - Red Version (USA, Europe) (SGB Enhanced)"),
            Entry((int)GameSystem.GameBoy, "FILEHASH", "Pokémon Ambrosia (2.9.0).gb", title: "Pokémon Ambrosia (2.9.0)"),
        };
        array[0]!["LibraryFileName"] = "GameBoy/official.zip";
        array[1]!["LibraryFileName"] = "GameBoy/Pokemon Ambrosia (2.9.0).gb";
        array[0]!["IsHack"] = true;

        var migrated = (JsonArray)LibraryImporter.RetitleFromRomContent(
            _libraryDir, h => h == officialHash ? KnownDumps.All.First(d => d.Title == "Pokémon Red Version") : null)(array)!;

        Assert.Equal("Pokémon Red Version", migrated[0]!["Title"]!.GetValue<string>());
        Assert.False(migrated[0]!["IsHack"]!.GetValue<bool>());
        Assert.Equal("Pokémon Ambrosia 2.9.0", migrated[1]!["Title"]!.GetValue<string>());
        Assert.True(migrated[1]!["IsHack"]!.GetValue<bool>());
    }

    [Fact]
    public void RetitleFromRomContentFallsBackToTheRecordedHashWhenTheFileIsGone()
    {
        var known = KnownDumps.All.First(d => d.Title == "Pokémon Gold Version");
        var array = new JsonArray { Entry((int)GameSystem.GameBoyColor, known.Sha256, "gold.gbc") };

        var migrated = (JsonArray)LibraryImporter.RetitleFromRomContent(_libraryDir)(array)!;

        Assert.Equal("Pokémon Gold Version", migrated[0]!["Title"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("Pokémon Ambrosia (2.9.0)", "Pokémon Ambrosia 2.9.0")]
    [InlineData("Pokemon Crystal Legacy (1.3.1)", "Pokémon Crystal Legacy 1.3.1")]
    [InlineData("Pokémon Dreamstone Mysteries (release 2025-11-21)", "Pokémon Dreamstone Mysteries (release 2025-11-21)")]
    [InlineData("Pokémon Already Fine (v2)", "Pokémon Already Fine v2")]
    [InlineData("Pokemonster Hack", "Pokemonster Hack")]
    [InlineData("red", "red")]
    public void HackTitlesKeepTheNameAndTidyTheAccentAndVersion(string stem, string expected) =>
        Assert.Equal(expected, LibraryTitles.ForHack(stem));

    [Theory]
    [InlineData("Pokemon.Dreamstone.Mysteries", "Pokémon Dreamstone Mysteries")]
    [InlineData("Pokemon_PureRed_v2.7.6", "Pokémon PureRed v2.7.6")]
    [InlineData("pokemon_gaia_v3.2", "pokemon gaia v3.2")]
    [InlineData("Pokémon Ambrosia (2.9.0)", "Pokémon Ambrosia 2.9.0")]
    public void PatchFileNamesBecomeReadableTitles(string stem, string expected) =>
        Assert.Equal(expected, LibraryTitles.ForPatch(stem));

    private sealed class KnownDumpImporter(string libraryRoot, string romHash) : LibraryImporter(libraryRoot)
    {
        protected override KnownDump? FindKnownDump(string sha256) =>
            string.Equals(sha256, romHash, StringComparison.OrdinalIgnoreCase) ? KnownDumps.All.First(d => d.Title == "Pokémon Red Version") : null;
    }

    private sealed class CorruptingLibraryImporter(string libraryRoot) : LibraryImporter(libraryRoot)
    {
        protected override void CopyFile(string sourcePath, string destPath)
        {
            File.Copy(sourcePath, destPath, overwrite: false);
            var bytes = File.ReadAllBytes(destPath);
            bytes[0] ^= 0xFF; // simulate a transfer that didn't land byte-identical
            File.WriteAllBytes(destPath, bytes);
        }
    }
}
