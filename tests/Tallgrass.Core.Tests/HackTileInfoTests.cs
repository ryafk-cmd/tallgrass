using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V12-3: what a hack tile shows: base game, author, version, and its cover card.</summary>
public class HackTileInfoTests
{
    private static LibraryEntry Official(string title, string sha) =>
        new(GameSystem.GameBoyColor, title, "", "USA/Europe", 2, "x.gbc", sha, DateTimeOffset.UtcNow, "x.gbc");

    private static readonly HackCatalogue Catalogue = HackCatalogue.Parse("""
        [
          { "id": "amb", "name": "Pokémon Ambrosia", "version": "2.9.0", "author": "Vortyne (GitHub account)", "patchFormat": "ips",
            "patchSha1": "0000000000000000000000000000000000000001",
            "baseGame": { "name": "Pokemon - Crystal Version (USA, Europe) (Rev 1)", "crc32": "3358E30A", "sha1": "" } },
          { "id": "vague", "name": "Pokémon Vague", "version": "unknown (as supplied)", "author": "not stated in supplied readme", "patchFormat": "ips",
            "patchSha1": "0000000000000000000000000000000000000002",
            "baseGame": { "name": "Pokemon - Red Version (USA, Europe)", "crc32": "9F7FDD53", "sha1": "" } }
        ]
        """);

    [Fact]
    public void KnownHackShowsItsTitleWithVersionAndCleanAuthorAndBase()
    {
        var record = Catalogue.FindById("amb")!;
        Assert.Equal("Pokémon Ambrosia 2.9.0", record.DisplayTitle);
        Assert.Equal("Vortyne", record.DisplayAuthor);

        var crystal = Official("Pokémon Crystal Version (Rev 1)", "AA");
        var hack = Official(record.DisplayTitle, "BB") with { IsHack = true, BaseSha256 = "AA", HackId = "amb" };
        var info = HackTileInfo.For(hack, [crystal, hack], Catalogue)!;

        Assert.Equal(["Based on Pokémon Crystal (Rev 1)", "by Vortyne"], info.Lines);
        Assert.Equal("2.9.0", info.Version);
    }

    [Fact]
    public void UnknownVersionAndAuthorAreLeftOutRatherThanShownAsUnknown()
    {
        var record = Catalogue.FindById("vague")!;
        Assert.Equal("Pokémon Vague", record.DisplayTitle);
        Assert.Null(record.DisplayAuthor);
        Assert.Null(record.UsableVersion);

        var hack = Official(record.DisplayTitle, "BB") with { IsHack = true, HackId = "vague" };
        var info = HackTileInfo.For(hack, [hack], Catalogue)!;

        Assert.Equal(["Based on Pokémon Red"], info.Lines); // no base entry in the manifest: the catalogue's base name is used
    }

    [Fact]
    public void HackTheCatalogueDoesNotKnowStillShowsItsBaseGame()
    {
        var red = Official("Pokémon Red Version", "AA");
        var hack = Official("Pokémon Red Plus 1.0", "BB") with { IsHack = true, BaseSha256 = "AA" };

        Assert.Equal(["Based on Pokémon Red"], HackTileInfo.For(hack, [red, hack], Catalogue)!.Lines);
        Assert.Empty(HackTileInfo.For(hack, [hack], Catalogue)!.Lines);
    }

    [Fact]
    public void OfficialGamesGetNoHackInfo()
    {
        Assert.Null(HackTileInfo.For(Official("Pokémon Red Version", "AA"), [], Catalogue));
    }

    [Fact]
    public void PatchingAKnownHackTitlesItFromTheCatalogueAndRemembersWhichHackItIs()
    {
        var work = Directory.CreateTempSubdirectory("tallgrass-hacktile-").FullName;
        try
        {
            var lib = Path.Combine(work, "lib");
            Directory.CreateDirectory(Path.Combine(lib, "GameBoy"));
            var rom = new byte[0x8000];
            System.Text.Encoding.ASCII.GetBytes("POKEMON RED").CopyTo(rom, 0x134);
            rom[0x104] = 0xCE; rom[0x105] = 0xED; rom[0x106] = 0x66; rom[0x107] = 0x66;
            File.WriteAllBytes(Path.Combine(lib, "GameBoy", "red.gb"), rom);
            var baseEntry = new LibraryEntry(GameSystem.GameBoy, "Pokémon Red Version", "", "USA/Europe", 1, Path.Combine("GameBoy", "red.gb"),
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom)), DateTimeOffset.UtcNow, "red.gb");
            VersionedJson.Write(Path.Combine(lib, "library.json"), new List<LibraryEntry> { baseEntry });

            var ips = new List<byte>("PATCH"u8.ToArray()) { 0, 2, 0, 0, 1, 7 };
            ips.AddRange("EOF"u8.ToArray());
            var patchPath = Path.Combine(work, "weird_file_name.ips");
            File.WriteAllBytes(patchPath, ips.ToArray());
            var catalogue = HackCatalogue.Parse($$"""
                [{ "id": "redplus", "name": "Pokemon Red Plus", "version": "1.3", "author": "Someone (named in readme)", "patchFormat": "ips",
                   "patchSha1": "{{RomHashes.Sha1Hex(ips.ToArray())}}",
                   "baseGame": { "name": "Pokemon - Red Version (USA, Europe)", "crc32": "{{RomHashes.Crc32Hex(rom)}}", "sha1": "{{RomHashes.Sha1Hex(rom)}}" } }]
                """);

            var result = HackPatching.Apply(lib, patchPath, null, catalogue);

            Assert.Equal(HackPatchStatus.Patched, result.Status);
            Assert.Equal("Pokémon Red Plus 1.3", result.Entry!.Title);
            Assert.Equal("redplus", result.Entry.HackId);
            var reloaded = new LibraryImporter(lib).ReadManifest().Single(e => e.IsHack);
            Assert.Equal("redplus", reloaded.HackId);
            Assert.Equal(["Based on Pokémon Red", "by Someone"], HackTileInfo.For(reloaded, new LibraryImporter(lib).ReadManifest(), catalogue)!.Lines);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }
}
