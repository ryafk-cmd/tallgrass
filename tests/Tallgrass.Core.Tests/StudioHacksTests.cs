using System.Globalization;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V114-8: finished Hack Studio hacks (a patch plus studio-hacks.json) are loaded only when the patch is present
/// and unchanged, and are added only when the patched game is the one the record names.</summary>
public class StudioHacksTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("tallgrass-studio-").FullName;
    private string Lib => Path.Combine(_work, "lib");
    private string Studio => Path.Combine(_work, "studio");

    public void Dispose()
    {
        Directory.Delete(_work, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static byte[] GbRom()
    {
        var h = new byte[0x8000];
        Array.Fill(h, (byte)0x11);
        Encoding.ASCII.GetBytes("STUDIOBASE").CopyTo(h, 0x134);
        h[0x143] = 0;
        h[0x104] = 0xCE; h[0x105] = 0xED; h[0x106] = 0x66; h[0x107] = 0x66;
        return h;
    }

    private static byte[] IpsPatch(int offset, byte value) =>
        [.. "PATCH"u8.ToArray(), (byte)(offset >> 16), (byte)(offset >> 8), (byte)offset, 0, 1, value, .. "EOF"u8.ToArray()];

    private LibraryEntry AddOfficial(byte[] rom)
    {
        var dir = Path.Combine(Lib, "GameBoy");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "base.gb");
        File.WriteAllBytes(path, rom);
        var entry = new LibraryEntry(GameSystem.GameBoy, "Studio Base", "", "USA/Europe", 1, Path.Combine("GameBoy", "base.gb"),
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom)), DateTimeOffset.UtcNow, "base.gb");
        VersionedJson.Write(Path.Combine(Lib, "library.json"), new List<LibraryEntry> { entry });
        return entry;
    }

    /// <summary>Writes the Studio folder with one record; the knobs make each kind of bad record.</summary>
    private (byte[] Base, byte[] Patch, string Target) WriteStudio(bool writePatch = true, bool patchChanged = false, string? targetOverride = null, bool noTarget = false)
    {
        var baseRom = GbRom();
        var patch = IpsPatch(0x200, 0x42);
        var patched = (byte[])baseRom.Clone();
        patched[0x200] = 0x42;
        var target = targetOverride ?? RomHashes.Sha1Hex(patched);
        Directory.CreateDirectory(Studio);
        if (writePatch)
        {
            File.WriteAllBytes(Path.Combine(Studio, "demo-1.0.ips"), patchChanged ? IpsPatch(0x201, 0x42) : patch);
        }

        var record = new Dictionary<string, object?>
        {
            ["id"] = "demo",
            ["name"] = "Demo Hack",
            ["version"] = "1.0",
            ["author"] = "Ryan (Hack Studio)",
            ["system"] = "GB",
            ["patchFormat"] = "ips",
            ["patchSha1"] = RomHashes.Sha1Hex(patch),
            ["baseGame"] = new Dictionary<string, string>
            {
                ["name"] = "Studio Base",
                ["crc32"] = RomHashes.Crc32(baseRom).ToString("X8", CultureInfo.InvariantCulture),
                ["sha1"] = RomHashes.Sha1Hex(baseRom),
            },
            ["finishedAt"] = "2026-10-04",
        };
        if (!noTarget)
        {
            record["targetSha1"] = target;
        }

        File.WriteAllText(Path.Combine(Studio, StudioHacks.ManifestName), JsonSerializer.Serialize(new[] { record }));
        return (baseRom, patch, target);
    }

    [Fact]
    public void NoFolderOrNoManifestGivesNothing()
    {
        Assert.Empty(StudioHacks.Load(null).Hacks);
        Assert.Empty(StudioHacks.Load(Path.Combine(_work, "nope")).Hacks);
        Directory.CreateDirectory(Studio);
        var set = StudioHacks.Load(Studio);
        Assert.Empty(set.Hacks);
        Assert.Empty(set.Dropped);
    }

    [Fact]
    public void ABrokenManifestGivesNothingAndSaysWhy()
    {
        Directory.CreateDirectory(Studio);
        File.WriteAllText(Path.Combine(Studio, StudioHacks.ManifestName), "{ not json");
        var set = StudioHacks.Load(Studio);
        Assert.Empty(set.Hacks);
        Assert.Single(set.Dropped);
    }

    [Fact]
    public void AGoodRecordIsLoadedWithItsProvenance()
    {
        WriteStudio();
        var set = StudioHacks.Load(Studio);
        var hack = Assert.Single(set.Hacks);
        Assert.Empty(set.Dropped);
        Assert.Equal("Hack Studio", hack.Record.Provenance);
        Assert.Equal("2026-10-04", hack.Record.FinishedAt);
        Assert.Equal(Path.Combine(Studio, "demo-1.0.ips"), hack.PatchPath);
        Assert.Contains("From the Hack Studio", new HackTileInfo(null, null, null, hack.Record.Provenance).Lines);
    }

    [Fact]
    public void AMissingPatchIsDropped()
    {
        WriteStudio(writePatch: false);
        var set = StudioHacks.Load(Studio);
        Assert.Empty(set.Hacks);
        Assert.Contains("missing", Assert.Single(set.Dropped));
    }

    [Fact]
    public void APatchWithTheWrongChecksumIsDropped()
    {
        WriteStudio(patchChanged: true);
        var set = StudioHacks.Load(Studio);
        Assert.Empty(set.Hacks);
        Assert.Contains("checksum differs", Assert.Single(set.Dropped));
    }

    [Fact]
    public void ARecordWithoutATargetChecksumIsDropped()
    {
        WriteStudio(noTarget: true);
        Assert.Empty(StudioHacks.Load(Studio).Hacks);
    }

    [Fact]
    public void AddPatchesTheBaseAndShelvesTheHackWithItsId()
    {
        var (baseRom, _, target) = WriteStudio();
        AddOfficial(baseRom);
        var hack = Assert.Single(StudioHacks.Load(Studio).Hacks);

        var result = StudioHacks.Add(Lib, hack);

        Assert.Equal(HackPatchStatus.Patched, result.Status);
        Assert.True(result.Entry!.IsHack);
        Assert.Equal("demo", result.Entry.HackId);
        var onDisk = File.ReadAllBytes(Path.Combine(Lib, result.Entry.LibraryFileName));
        Assert.Equal(target, RomHashes.Sha1Hex(onDisk));
    }

    [Fact]
    public void AddRefusesAndAddsNothingWhenTheResultIsNotTheFinishedGame()
    {
        var (baseRom, _, _) = WriteStudio(targetOverride: new string('A', 40));
        AddOfficial(baseRom);
        var hack = Assert.Single(StudioHacks.Load(Studio).Hacks);

        var result = StudioHacks.Add(Lib, hack);

        Assert.NotEqual(HackPatchStatus.Patched, result.Status);
        Assert.Contains("nothing was added", result.Message);
        Assert.DoesNotContain(new LibraryImporter(Lib).ReadManifest(), e => e.IsHack);
    }

    [Fact]
    public void AddWithoutTheBaseGameSaysToAddItFirst()
    {
        WriteStudio();
        var hack = Assert.Single(StudioHacks.Load(Studio).Hacks);
        Directory.CreateDirectory(Lib);

        var result = StudioHacks.Add(Lib, hack);

        Assert.Equal(HackPatchStatus.NoBaseInLibrary, result.Status);
    }

    [Fact]
    public void WithAddsStudioRecordsToACatalogueAndTheyWin()
    {
        WriteStudio();
        var record = Assert.Single(StudioHacks.Load(Studio).Hacks).Record;
        var catalogue = HackCatalogue.Empty.With([record]);
        Assert.Equal("Hack Studio", catalogue.FindById("demo")!.Provenance);
    }
}
