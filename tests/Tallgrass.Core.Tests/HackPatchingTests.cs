using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V12-1: patch a base game from the library into a hack tile. Base games here are synthetic ROMs written
/// straight into a library manifest as official (IsHack false), since a synthetic file's hash is not a real dump's.</summary>
public class HackPatchingTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("tallgrass-hackpatch-").FullName;
    private string Lib => Path.Combine(_work, "lib");

    public void Dispose()
    {
        Directory.Delete(_work, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static byte[] GbRom(string title, byte fill)
    {
        var h = new byte[0x8000];
        Array.Fill(h, fill);
        Encoding.ASCII.GetBytes(title).CopyTo(h, 0x134);
        h[0x143] = 0;
        h[0x104] = 0xCE; h[0x105] = 0xED; h[0x106] = 0x66; h[0x107] = 0x66;
        return h;
    }

    /// <summary>Puts <paramref name="rom"/> into the library as an official game (loose or zipped) and returns its entry.</summary>
    private LibraryEntry AddOfficial(string fileName, byte[] rom, string title, bool zipped = false)
    {
        var dir = Path.Combine(Lib, "GameBoy");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, fileName);
        if (zipped)
        {
            using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
            var e = zip.CreateEntry(Path.ChangeExtension(fileName, ".gb"));
            using var s = e.Open();
            s.Write(rom);
        }
        else
        {
            File.WriteAllBytes(path, rom);
        }

        var entry = new LibraryEntry(GameSystem.GameBoy, title, "", "USA/Europe", 1, Path.Combine("GameBoy", fileName),
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))), DateTimeOffset.UtcNow, fileName);
        var manifest = Path.Combine(Lib, "library.json");
        var all = new List<LibraryEntry>(File.Exists(manifest) ? new LibraryImporter(Lib).ReadManifest() : []) { entry };
        VersionedJson.Write(manifest, all);
        return entry;
    }

    private static byte[] Ips(params (int Offset, byte[] Data)[] records)
    {
        var p = new List<byte>("PATCH"u8.ToArray());
        foreach (var (offset, data) in records)
        {
            p.AddRange([(byte)(offset >> 16), (byte)(offset >> 8), (byte)offset, (byte)(data.Length >> 8), (byte)data.Length]);
            p.AddRange(data);
        }

        p.AddRange("EOF"u8.ToArray());
        return p.ToArray();
    }

    private static void AddVarint(List<byte> to, ulong value)
    {
        while (true)
        {
            var x = (byte)(value & 0x7F);
            value >>= 7;
            if (value == 0)
            {
                to.Add((byte)(0x80 | x));
                return;
            }

            to.Add(x);
            value--;
        }
    }

    /// <summary>A UPS patch that XORs byte <paramref name="at"/> of <paramref name="source"/> to <paramref name="value"/>.</summary>
    private static byte[] Ups(byte[] source, int at, byte value)
    {
        var patch = new List<byte>("UPS1"u8.ToArray());
        AddVarint(patch, (ulong)source.Length);
        AddVarint(patch, (ulong)source.Length);
        AddVarint(patch, (ulong)at);
        patch.Add((byte)(source[at] ^ value));
        patch.Add(0);
        var target = (byte[])source.Clone();
        target[at] = value;
        var tail = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(tail, RomHashes.Crc32(source));
        BinaryPrimitives.WriteUInt32LittleEndian(tail.AsSpan(4), RomHashes.Crc32(target));
        patch.AddRange(tail);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(crc, RomHashes.Crc32(patch.ToArray()));
        patch.AddRange(crc);
        return patch.ToArray();
    }

    private string WritePatch(string name, byte[] bytes)
    {
        var path = Path.Combine(_work, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void UpsPatchFindsItsBaseByChecksumAndShelvesALinkedHack()
    {
        var crystal = GbRom("CRYSTAL", 0x11);
        AddOfficial("other.gb", GbRom("OTHER", 0x22), "Some Other Game");
        var baseEntry = AddOfficial("crystal.gb", crystal, "Pokémon Crystal Version");
        var patch = WritePatch("Pokémon Ambrosia (2.9.0).ups", Ups(crystal, 0x4000, 0x77));

        var result = HackPatching.Apply(Lib, patch);

        Assert.Equal(HackPatchStatus.Patched, result.Status);
        var entry = result.Entry!;
        Assert.Equal("Pokémon Ambrosia 2.9.0", entry.Title);
        Assert.True(entry.IsHack);
        Assert.Equal(baseEntry.Sha256, entry.BaseSha256);
        Assert.Equal("USA/Europe", entry.Region);
        Assert.Equal(1, entry.Generation);
        var stored = File.ReadAllBytes(Path.Combine(Lib, entry.LibraryFileName));
        Assert.Equal(0x77, stored[0x4000]);
        Assert.Equal(0x11, stored[0x4001]);
        Assert.Contains(new LibraryImporter(Lib).ReadManifest(), e => e.Sha256 == entry.Sha256 && e.BaseSha256 == baseEntry.Sha256);
    }

    [Fact]
    public void ZippedBaseGamesArePatchedToo()
    {
        var rom = GbRom("RED", 0x33);
        var baseEntry = AddOfficial("red.zip", rom, "Pokémon Red Version", zipped: true);
        var patch = WritePatch("Red Plus.ups", Ups(rom, 0x100, 0x55));

        var result = HackPatching.Apply(Lib, patch);

        Assert.Equal(HackPatchStatus.Patched, result.Status);
        Assert.Equal(baseEntry.Sha256, result.Entry!.BaseSha256);
        Assert.EndsWith(".gb", result.Entry.LibraryFileName);
    }

    [Fact]
    public void AddingTheSamePatchTwiceDoesNotDuplicateTheHack()
    {
        var rom = GbRom("RED", 0x33);
        AddOfficial("red.gb", rom, "Pokémon Red Version");
        var patch = WritePatch("Red Plus.ups", Ups(rom, 0x100, 0x55));

        Assert.Equal(HackPatchStatus.Patched, HackPatching.Apply(Lib, patch).Status);
        var second = HackPatching.Apply(Lib, patch);

        Assert.Equal(HackPatchStatus.AlreadyInLibrary, second.Status);
        Assert.Equal(2, new LibraryImporter(Lib).ReadManifest().Count);
    }

    [Fact]
    public void UpsPatchForAGameNotInTheLibraryIsRefusedWithAPlainReasonAndNothingAdded()
    {
        AddOfficial("red.gb", GbRom("RED", 0x33), "Pokémon Red Version");
        var missing = GbRom("GOLD", 0x44);
        var patch = WritePatch("Gold Plus.ups", Ups(missing, 0x10, 0x01));

        var result = HackPatching.Apply(Lib, patch);

        Assert.Equal(HackPatchStatus.WrongBase, result.Status);
        Assert.Contains("Gold Plus.ups", result.Message);
        Assert.Contains("CRC32", result.Message);
        Assert.Single(new LibraryImporter(Lib).ReadManifest());
    }

    [Fact]
    public void IpsPatchWithOneFittingGameUsesItAndWithSeveralAsksTheCaller()
    {
        var a = AddOfficial("a.gb", GbRom("A", 0x01), "Game A");
        var b = AddOfficial("b.gb", GbRom("B", 0x02), "Game B");
        var patch = WritePatch("Tweak.ips", Ips((0x200, [1, 2, 3])));

        IReadOnlyList<LibraryEntry>? offered = null;
        var result = HackPatching.Apply(Lib, patch, (_, fits) => { offered = fits; return fits.First(e => e.Title == "Game B"); });

        Assert.Equal(2, offered!.Count);
        Assert.Equal(HackPatchStatus.Patched, result.Status);
        Assert.Equal(b.Sha256, result.Entry!.BaseSha256);
        Assert.NotEqual(a.Sha256, result.Entry.BaseSha256);
        Assert.Equal("Tweak", result.Entry.Title);
        Assert.Equal(3, File.ReadAllBytes(Path.Combine(Lib, result.Entry.LibraryFileName))[0x202]);
    }

    [Fact]
    public void IpsPatchWithSeveralFittingGamesAndNoChoiceAddsNothing()
    {
        AddOfficial("a.gb", GbRom("A", 0x01), "Game A");
        AddOfficial("b.gb", GbRom("B", 0x02), "Game B");
        var patch = WritePatch("Tweak.ips", Ips((0x200, [1])));

        var result = HackPatching.Apply(Lib, patch, (_, _) => null);

        Assert.Equal(HackPatchStatus.BaseNotChosen, result.Status);
        Assert.Equal(2, new LibraryImporter(Lib).ReadManifest().Count);
    }

    [Fact]
    public void IpsPatchThatGrowsTheRomIsStillAppliedToTheOnlyGame()
    {
        // V12-7 review M2: expanded-ROM IPS hacks write past the base's end; that is not a wrong base.
        AddOfficial("a.gb", GbRom("A", 0x01), "Game A");
        var patch = WritePatch("Huge.ips", Ips((0x100000, [1, 2])));

        var result = HackPatching.Apply(Lib, patch);

        Assert.Equal(HackPatchStatus.Patched, result.Status);
        var built = Directory.EnumerateFiles(Lib, "*.gb", SearchOption.AllDirectories).Where(f => new FileInfo(f).Length > 0x100000).ToList();
        Assert.Single(built);
    }

    [Fact]
    public void AMissingPatchFileIsAPlainLineNotACrash()
    {
        AddOfficial("a.gb", GbRom("A", 0x01), "Game A");

        var result = HackPatching.Apply(Lib, Path.Combine(_work, "nowhere", "gone.ips"));

        Assert.Equal(HackPatchStatus.BadPatch, result.Status);
        Assert.Contains("could not be read", result.Message);
    }

    [Fact]
    public void AHackIsNeverOfferedAsABaseAndAnEmptyLibraryAsksForTheOriginalGame()
    {
        var patch = WritePatch("Tweak.ips", Ips((0x10, [1])));

        Assert.Equal(HackPatchStatus.NoBaseInLibrary, HackPatching.Apply(Lib, patch).Status);

        var hackRom = WritePatch("hack.gb", GbRom("HACK", 0x09));
        new LibraryImporter(Lib).Import(hackRom, _ => false); // synthetic ROM => imported as a hack
        Assert.Equal(HackPatchStatus.NoBaseInLibrary, HackPatching.Apply(Lib, patch).Status);
    }

    [Fact]
    public void GarbageFileIsBadPatchAndPatchDetectionChecksTheHeader()
    {
        AddOfficial("a.gb", GbRom("A", 0x01), "Game A");
        var junk = WritePatch("junk.ips", [1, 2, 3, 4, 5, 6, 7, 8]);
        var real = WritePatch("real.ips", Ips((0x10, [1])));
        var notPatch = WritePatch("game.gb", GbRom("A", 1));

        Assert.False(HackPatching.IsPatchFile(junk));
        Assert.True(HackPatching.IsPatchFile(real));
        Assert.False(HackPatching.IsPatchFile(notPatch));
        Assert.Equal(HackPatchStatus.BadPatch, HackPatching.Apply(Lib, junk).Status);
    }

    [Fact]
    public void BatchImportRoutesPatchesAndReportsProblemsInTheSummary()
    {
        var rom = GbRom("RED", 0x33);
        AddOfficial("red.gb", rom, "Pokémon Red Version");
        var good = WritePatch("Red Plus.ups", Ups(rom, 0x100, 0x55));
        var wrong = WritePatch("Gold Plus.ups", Ups(GbRom("GOLD", 0x44), 0x10, 0x01));

        var summary = LibraryImportBatch.Run(Lib, [good, wrong]);

        Assert.Single(summary.Imported);
        Assert.Single(summary.PatchProblems);
        Assert.Equal(2, summary.Total);
        Assert.Contains("Added Red Plus.", summary.Describe());
        Assert.Contains("Gold Plus.ups", summary.Describe());
    }

    [Fact]
    public void BaseLinkSurvivesAManifestReload()
    {
        var rom = GbRom("RED", 0x33);
        var baseEntry = AddOfficial("red.gb", rom, "Pokémon Red Version");
        HackPatching.Apply(Lib, WritePatch("Red Plus.ups", Ups(rom, 0x100, 0x55)));

        var reloaded = new LibraryImporter(Lib).ReadManifest();

        Assert.Null(reloaded.First(e => e.Sha256 == baseEntry.Sha256).BaseSha256);
        Assert.Equal(baseEntry.Sha256, reloaded.Single(e => e.IsHack).BaseSha256);
    }

    private static HackCatalogue CatalogueFor(byte[] patch, byte[] baseRom, string baseName) =>
        HackCatalogue.Parse($$"""
            [{ "id": "t", "name": "Test Hack", "patchFormat": "ips", "patchSha1": "{{RomHashes.Sha1Hex(patch)}}",
               "baseGame": { "name": "{{baseName}}", "crc32": "{{RomHashes.Crc32Hex(baseRom)}}", "sha1": "{{RomHashes.Sha1Hex(baseRom)}}" } }]
            """);

    [Fact]
    public void IpsPatchTheCatalogueKnowsFindsItsBaseWithoutAskingTheCaller()
    {
        AddOfficial("a.gb", GbRom("A", 0x01), "Game A");
        var wanted = GbRom("B", 0x02);
        var b = AddOfficial("b.gb", wanted, "Game B");
        var ips = Ips((0x200, [1, 2, 3]));
        var patch = WritePatch("Tweak.ips", ips);

        var result = HackPatching.Apply(Lib, patch, (_, _) => throw new InvalidOperationException("must not ask"),
            CatalogueFor(ips, wanted, "Pokemon - Blue Version (USA, Europe)"));

        Assert.Equal(HackPatchStatus.Patched, result.Status);
        Assert.Equal(b.Sha256, result.Entry!.BaseSha256);
    }

    [Fact]
    public void IpsPatchForAnotherVersionOfAGameYouHaveSaysWhatItNeedsAndWhatYouHave()
    {
        AddOfficial("crystal.gb", GbRom("CRYSTAL", 0x11), "Pokémon Crystal Version");
        var rev1 = GbRom("CRYSTAL", 0x12);
        var ips = Ips((0x200, [1]));
        var patch = WritePatch("Ambrosia.ips", ips);

        var result = HackPatching.Apply(Lib, patch, null,
            CatalogueFor(ips, rev1, "Pokemon - Crystal Version (USA, Europe) (Rev 1)"));

        Assert.Equal(HackPatchStatus.WrongBase, result.Status);
        Assert.Contains("needs Pokémon Crystal (Rev 1)", result.Message);
        Assert.Contains("you have Pokémon Crystal (original release)", result.Message);
        Assert.Single(new LibraryImporter(Lib).ReadManifest());
    }

    [Fact]
    public void IpsPatchWhoseGameIsMissingSaysSoAndSameSizeGamesAreNotMistakenForIt()
    {
        AddOfficial("red.gb", GbRom("RED", 0x33), "Pokémon Red Version");
        var gold = GbRom("GOLD", 0x44);
        var ips = Ips((0x200, [1]));
        var patch = WritePatch("Gold Plus.ips", ips);

        var result = HackPatching.Apply(Lib, patch, (_, _) => throw new InvalidOperationException("must not ask"),
            CatalogueFor(ips, gold, "Pokemon - Gold Version (USA, Europe)"));

        Assert.Equal(HackPatchStatus.WrongBase, result.Status);
        Assert.Contains("needs Pokémon Gold", result.Message);
        Assert.Contains("not in your library", result.Message);
    }

    [Fact]
    public void UpsPatchForAKnownBaseNamesItInTheWrongBaseMessage()
    {
        AddOfficial("crystal.gb", GbRom("CRYSTAL", 0x11), "Pokémon Crystal Version (Rev 1)");
        var rev0 = GbRom("CRYSTAL", 0x12);
        var other = Ips((0x10, [1])); // stands in for a catalogue record whose base is rev0
        var patch = WritePatch("Legacy.ups", Ups(rev0, 0x100, 0x55));

        var result = HackPatching.Apply(Lib, patch, null, CatalogueFor(other, rev0, "Pokemon - Crystal Version (USA)"));

        Assert.Equal(HackPatchStatus.WrongBase, result.Status);
        Assert.Contains("needs Pokémon Crystal (CRC32 " + RomHashes.Crc32Hex(rev0) + ")", result.Message);
        Assert.Contains("you have Pokémon Crystal (Rev 1)", result.Message);
    }

    /// <summary>A BPS patch that sets byte <paramref name="at"/> of <paramref name="source"/> to <paramref name="value"/>
    /// (SourceRead, TargetRead 1, SourceRead).</summary>
    private static byte[] Bps(byte[] source, int at, byte value)
    {
        var patch = new List<byte>("BPS1"u8.ToArray());
        AddVarint(patch, (ulong)source.Length);
        AddVarint(patch, (ulong)source.Length);
        AddVarint(patch, 0);
        AddVarint(patch, ((ulong)at - 1) << 2);
        AddVarint(patch, 1);
        patch.Add(value);
        AddVarint(patch, ((ulong)(source.Length - at - 1) - 1) << 2);
        var target = (byte[])source.Clone();
        target[at] = value;
        var tail = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(tail, RomHashes.Crc32(source));
        BinaryPrimitives.WriteUInt32LittleEndian(tail.AsSpan(4), RomHashes.Crc32(target));
        patch.AddRange(tail);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(crc, RomHashes.Crc32(patch.ToArray()));
        patch.AddRange(crc);
        return patch.ToArray();
    }

    /// <summary>Task V183-2: the patch was made for <c>made</c>; the library holds <c>have</c>, the same size with one byte
    /// different (another revision).</summary>
    private (LibraryEntry Have, byte[] Made) OtherRevision()
    {
        var made = GbRom("CRYSTAL", 0x11);
        var have = (byte[])made.Clone();
        have[0x7000] ^= 0x5A;
        return (AddOfficial("crystal.gb", have, "Pokémon Crystal Version"), made);
    }

    [Theory]
    [InlineData("ups")]
    [InlineData("bps")]
    public void AChecksumMismatchIsRefusedWithoutAChoiceAndAppliedAnywayWhenThePlayerSaysSo(string format)
    {
        var (have, made) = OtherRevision();
        var bytes = format == "ups" ? Ups(made, 0x4000, 0x77) : Bps(made, 0x4000, 0x77);
        var patch = WritePatch("Crystal Plus." + format, bytes);

        Assert.Equal(HackPatchStatus.WrongBase, HackPatching.Apply(Lib, patch).Status);
        var asked = new List<PatchMismatch>();
        var declined = HackPatching.Apply(Lib, patch, applyAnyway: m => { asked.Add(m); return false; });
        Assert.Equal(HackPatchStatus.WrongBase, declined.Status);
        Assert.Contains("CRC32", declined.Message);
        Assert.Single(new LibraryImporter(Lib).ReadManifest());
        var mismatch = Assert.Single(asked);
        Assert.Equal(have.Sha256, mismatch.Base.Sha256);
        Assert.Equal("Crystal Plus." + format, mismatch.PatchName);
        Assert.Contains("CRC32 " + RomHashes.Crc32Hex(made), mismatch.Need);

        var forced = HackPatching.Apply(Lib, patch, applyAnyway: _ => true);

        Assert.Equal(HackPatchStatus.Patched, forced.Status);
        Assert.Equal(have.Sha256, forced.Entry!.BaseSha256);
        Assert.NotNull(forced.Warning);
        Assert.Contains("different version", forced.Warning);
        Assert.Contains("different version", forced.Message);
        var stored = File.ReadAllBytes(Path.Combine(Lib, forced.Entry.LibraryFileName));
        Assert.Equal(0x77, stored[0x4000]);
        Assert.Equal(0x11 ^ 0x5A, stored[0x7000]);
    }

    [Fact]
    public void ApplyAnywayIsNeverAskedForAMatchingBaseACorruptPatchAStudioPatchOrAnotherSize()
    {
        var rom = GbRom("RED", 0x33);
        AddOfficial("red.gb", rom, "Pokémon Red Version");
        bool Never(PatchMismatch _) => throw new InvalidOperationException("must not ask");

        var good = HackPatching.Apply(Lib, WritePatch("Red Plus.ups", Ups(rom, 0x100, 0x55)), applyAnyway: Never);
        Assert.Equal(HackPatchStatus.Patched, good.Status);
        Assert.Null(good.Warning);

        var other = GbRom("RED", 0x34);
        var corrupt = Ups(other, 0x100, 0x55);
        corrupt[^1] ^= 0xFF;
        Assert.Equal(HackPatchStatus.BadPatch, HackPatching.Apply(Lib, WritePatch("Corrupt.ups", corrupt), applyAnyway: Never).Status);

        Assert.Equal(HackPatchStatus.WrongBase, HackPatching.Apply(Lib, WritePatch("Studio.ups", Ups(other, 0x100, 0x55)),
            expectedResultSha1: "00", applyAnyway: Never).Status);

        var bigger = new byte[0x10000];
        rom.CopyTo(bigger, 0);
        Assert.Equal(HackPatchStatus.WrongBase, HackPatching.Apply(Lib, WritePatch("Big.ups", Ups(bigger, 0x100, 0x55)), applyAnyway: Never).Status);
        Assert.Equal(2, new LibraryImporter(Lib).ReadManifest().Count);
    }

    [Fact]
    public void SeveralSameSizeGamesAreOfferedThroughTheBasePickerFirst()
    {
        var a = AddOfficial("a.gb", GbRom("A", 0x01), "Game A");
        var b = AddOfficial("b.gb", GbRom("B", 0x02), "Game B");
        var patch = WritePatch("Hack.bps", Bps(GbRom("C", 0x03), 0x200, 0x09));
        IReadOnlyList<LibraryEntry>? offered = null;

        var result = HackPatching.Apply(Lib, patch, (_, list) => { offered = list; return list[1]; }, applyAnyway: m => m.Base.Sha256 == b.Sha256);

        Assert.Equal(HackPatchStatus.Patched, result.Status);
        Assert.Equal(b.Sha256, result.Entry!.BaseSha256);
        Assert.Equal([a.Sha256, b.Sha256], offered!.Select(e => e.Sha256));
        Assert.Equal(HackPatchStatus.WrongBase, HackPatching.Apply(Lib, WritePatch("Hack2.bps", Bps(GbRom("C", 0x03), 0x201, 0x09)),
            (_, _) => null, applyAnyway: _ => true).Status);
    }

    [Fact]
    public void ACataloguedIpsOnTheWrongRevisionIsOfferedOnTheSameGame()
    {
        var have = AddOfficial("crystal.gb", GbRom("CRYSTAL", 0x11), "Pokémon Crystal Version");
        AddOfficial("red.gb", GbRom("RED", 0x33), "Pokémon Red Version");
        var rev1 = GbRom("CRYSTAL", 0x12);
        var ips = Ips((0x200, [1]));
        PatchMismatch? asked = null;

        var result = HackPatching.Apply(Lib, WritePatch("Ambrosia.ips", ips), null,
            CatalogueFor(ips, rev1, "Pokemon - Crystal Version (USA, Europe) (Rev 1)"), applyAnyway: m => { asked = m; return true; });

        Assert.Equal(HackPatchStatus.Patched, result.Status);
        Assert.Equal(have.Sha256, asked!.Base.Sha256);
        Assert.Contains("Pokémon Crystal (Rev 1)", asked.Need);
        Assert.Equal(have.Sha256, result.Entry!.BaseSha256);
        Assert.NotNull(result.Warning);
    }

    [Fact]
    public void AnAppliedAnywayHackIsNamedInTheImportSummary()
    {
        var (_, made) = OtherRevision();
        var patch = WritePatch("Crystal Plus.ups", Ups(made, 0x4000, 0x77));
        var logged = new List<string>();

        var classic = LibraryImportBatch.Run(Lib, [patch]);
        Assert.Single(classic.PatchProblems);
        Assert.Empty(classic.PatchWarnings);

        var summary = LibraryImportBatch.Run(Lib, [patch], logged.Add, applyAnyway: _ => true);

        Assert.Single(summary.Imported);
        Assert.Single(summary.PatchWarnings);
        Assert.Empty(summary.PatchProblems);
        Assert.Contains("Added Crystal Plus.", summary.Describe());
        Assert.Contains("made for a different version, so it may not run right", summary.Describe());
        Assert.Contains(logged, l => l.Contains("applied anyway", StringComparison.Ordinal));
    }

    [Fact]
    public void LibraryHacksJsonIsPickedUpNextToTheManifest()
    {
        AddOfficial("a.gb", GbRom("A", 0x01), "Game A");
        var wanted = GbRom("B", 0x02);
        var b = AddOfficial("b.gb", wanted, "Game B");
        var ips = Ips((0x200, [9]));
        File.WriteAllText(Path.Combine(Lib, "hacks.json"), $$"""
            [{ "id": "mine", "name": "Mine", "patchFormat": "ips", "patchSha1": "{{RomHashes.Sha1Hex(ips)}}",
               "baseGame": { "name": "Pokemon - Blue Version", "crc32": "{{RomHashes.Crc32Hex(wanted)}}", "sha1": "" } }]
            """);

        var result = HackPatching.Apply(Lib, WritePatch("Mine.ips", ips), (_, _) => throw new InvalidOperationException("must not ask"));

        Assert.Equal(HackPatchStatus.Patched, result.Status);
        Assert.Equal(b.Sha256, result.Entry!.BaseSha256);
    }

    /// <summary>A BSP script (task V183-3): checks the base game's SHA-1 and refuses with "Wrong game." when it differs,
    /// else writes 0x77 at 0x4000 and prints "Thanks".</summary>
    private static byte[] BspCheckingBase(byte[] baseRom)
    {
        var code = new List<byte>();
        void Word(uint x) => code.AddRange(BitConverter.GetBytes(x));
        code.Add(0x16); code.Add(0); Word(58); // checksha1 v0, sha
        code.Add(0x58); code.Add(0); Word(22); // jumpz v0, ok
        code.Add(0x68); Word(39); // print "Wrong game."
        code.Add(0x06); Word(1); // exit 1
        code.Add(0x60); Word(0x4000); // ok (22): seek 0x4000
        code.Add(0x18); code.Add(0x77); // writebyte
        code.Add(0x68); Word(51); // print "Thanks"
        code.Add(0x06); Word(0); // exit 0
        Assert.Equal(39, code.Count);
        code.AddRange("Wrong game. Thanks "u8.ToArray());
        code.AddRange(Convert.FromHexString(RomHashes.Sha1Hex(baseRom)));
        return code.ToArray();
    }

    [Fact]
    public void BspPatchRunsOnItsBaseAndShelvesAHackWithTheScriptsText()
    {
        var rom = GbRom("CRYSTAL", 0x11);
        var baseEntry = AddOfficial("crystal.gb", rom, "Pokémon Crystal Version");
        var patch = WritePatch("Prism Mini.bsp", BspCheckingBase(rom));

        Assert.True(HackPatching.IsPatchFile(patch));
        var result = HackPatching.Apply(Lib, patch);

        Assert.Equal(HackPatchStatus.Patched, result.Status);
        Assert.Contains("The patch says: Thanks", result.Message);
        Assert.Equal(baseEntry.Sha256, result.Entry!.BaseSha256);
        Assert.Equal(0x77, File.ReadAllBytes(Path.Combine(Lib, result.Entry.LibraryFileName))[0x4000]);
    }

    [Fact]
    public void ABspPatchOffersOnlyTheGamesItsScriptAccepts()
    {
        var rom = GbRom("CRYSTAL", 0x11);
        AddOfficial("crystal.gb", rom, "Pokémon Crystal Version");
        AddOfficial("other.gb", GbRom("OTHER", 0x22), "Some Other Game");
        var patch = WritePatch("Prism Mini.bsp", BspCheckingBase(rom));

        // V183-3e: the script is dry-run on each game, so the game it refuses is never offered and the one it accepts is
        // used without a question.
        var asked = false;
        var right = HackPatching.Apply(Lib, patch, (_, _) => { asked = true; return null; });
        Assert.Equal(HackPatchStatus.Patched, right.Status);
        Assert.False(asked);
        Assert.Equal(3, new LibraryImporter(Lib).ReadManifest().Count);
    }

    [Fact]
    public void ABspPatchNoGameInTheLibraryAcceptsIsRefusedBeforeAnyQuestion()
    {
        AddOfficial("other.gb", GbRom("OTHER", 0x22), "Some Other Game");
        AddOfficial("third.gb", GbRom("THIRD", 0x33), "Third Game");
        var patch = WritePatch("Prism Mini.bsp", BspCheckingBase(GbRom("CRYSTAL", 0x11)));

        var asked = false;
        var result = HackPatching.Apply(Lib, patch, (_, _) => { asked = true; return null; });

        Assert.Equal(HackPatchStatus.WrongBase, result.Status);
        Assert.Contains("none of the games in your library is accepted", result.Message);
        Assert.False(asked);
        Assert.Equal(2, new LibraryImporter(Lib).ReadManifest().Count);
    }

    /// <summary>A BSP script that seeks far past any small game and reads a byte there, then exits 0.</summary>
    private static byte[] BspReadingFarPastTheGame()
    {
        var code = new List<byte>();
        void Word(uint x) => code.AddRange(BitConverter.GetBytes(x));
        code.Add(0x60); Word(0x100000); // seek 1 MB
        code.Add(0x0c); code.Add(0); // readbyte v0
        code.Add(0x06); Word(0); // exit 0
        return code.ToArray();
    }

    [Fact]
    public void ABspScriptThatRunsOffTheEndOfEveryWrongGameIsNoGameFitsNotABadPatch()
    {
        // Review of 1.83.0, finding 4: reading past a wrong game's end is that game's refusal, not a broken script.
        AddOfficial("other.gb", GbRom("OTHER", 0x22), "Some Other Game");
        AddOfficial("third.gb", GbRom("THIRD", 0x33), "Third Game");
        var patch = WritePatch("Far.bsp", BspReadingFarPastTheGame());

        var result = HackPatching.Apply(Lib, patch, (_, _) => null);

        Assert.Equal(HackPatchStatus.WrongBase, result.Status);
        Assert.Contains("none of the games in your library is accepted", result.Message);
    }

    [Fact]
    public void ABspScriptThatCannotRunAtAllIsStillABadPatch()
    {
        AddOfficial("other.gb", GbRom("OTHER", 0x22), "Some Other Game");
        var patch = WritePatch("Broken.bsp", [0xFF, 0xFF, 0xFF, 0xFF]); // an opcode that does not exist

        var result = HackPatching.Apply(Lib, patch, (_, _) => null);

        Assert.Equal(HackPatchStatus.BadPatch, result.Status);
    }

    [Fact]
    public void AGameLargerThanABspCanHoldIsNotOfferedAsABase()
    {
        // Review of 1.83.0, finding 3: it is refused by size, before the file is read. Review of 1.84.0, minor 1: the file is
        // held open exclusively, so any attempt to read it throws (BspPatcher alone would refuse it as WrongBase either way).
        var big = GbRom("BIG", 0x44);
        Array.Resize(ref big, BspPatcher.MaxBuffer + 1);
        var entry = AddOfficial("big.gb", big, "Big Game");
        var patch = WritePatch("Prism Mini.bsp", BspCheckingBase(GbRom("CRYSTAL", 0x11)));

        using var held = new FileStream(Path.Combine(Lib, entry.LibraryFileName), FileMode.Open, FileAccess.Read, FileShare.None);
        var result = HackPatching.Apply(Lib, patch, (_, _) => null);

        Assert.Equal(HackPatchStatus.WrongBase, result.Status);
    }

    [Fact]
    public void AScriptThatReadsPastEveryGameIsNotOfferedAnyOfThem()
    {
        // Review of 1.84.0, minor 3: running off the end of a game is that game's refusal, told by type (BspReadPastGameException),
        // so a script that does it on every game says "no game fits", never "bad patch".
        AddOfficial("crystal.gb", GbRom("CRYSTAL", 0x11), "Pokémon Crystal Version");
        var code = new List<byte> { 0x60 };
        code.AddRange(BitConverter.GetBytes(0x7FFF_FFF0u)); // seek far past any game
        code.AddRange([0x0c, 0]); // readbyte v0
        code.Add(0x06);
        code.AddRange(BitConverter.GetBytes(0u)); // exit 0
        var patch = WritePatch("Overreader.bsp", code.ToArray());

        var result = HackPatching.Apply(Lib, patch, (_, _) => null);

        Assert.Equal(HackPatchStatus.WrongBase, result.Status);
    }

    /// <summary>A BSP script with its own menu (task V183-3d): prints "Pick a build:", asks "Release ROM / Debug ROM", then
    /// writes 0x55 at 0x4000 for Release (answer 0) or 0x66 for Debug.</summary>
    private static byte[] BspWithAMenu()
    {
        var code = new List<byte>();
        void Word(uint x) => code.AddRange(BitConverter.GetBytes(x));
        code.Add(0x68); Word(41); // print "Pick a build:"
        code.Add(0x6a); code.Add(0); Word(77); // menu v0, list
        code.Add(0x58); code.Add(0); Word(29); // jumpz v0, release
        code.Add(0x60); Word(0x4000); // seek 0x4000
        code.Add(0x18); code.Add(0x66); // writebyte (Debug)
        code.Add(0x06); Word(0); // exit 0
        code.Add(0x60); Word(0x4000); // release (29): seek 0x4000
        code.Add(0x18); code.Add(0x55); // writebyte (Release)
        code.Add(0x06); Word(0); // exit 0
        Assert.Equal(41, code.Count);
        code.AddRange("Pick a build:\0Release ROM\0Debug ROM\0"u8.ToArray());
        Assert.Equal(77, code.Count);
        Word(55); Word(67); Word(0xffffffff);
        return code.ToArray();
    }

    [Fact]
    public void ABspMenuIsAnsweredThroughTheImportAndCancelAddsNothing()
    {
        AddOfficial("crystal.gb", GbRom("CRYSTAL", 0x11), "Pokémon Crystal Version");
        var patch = WritePatch("Prism Mini.bsp", BspWithAMenu());

        var refused = LibraryImportBatch.Run(Lib, [patch]);
        Assert.Contains(refused.PatchProblems, p => p.Contains("cannot answer", StringComparison.Ordinal));

        var cancelled = LibraryImportBatch.Run(Lib, [patch], bspMenu: (_, _, _) => null);
        Assert.Empty(cancelled.Imported);
        Assert.Contains(cancelled.PatchProblems, p => p.Contains("no choice was made, so nothing was added", StringComparison.Ordinal));
        Assert.Single(new LibraryImporter(Lib).ReadManifest());

        string? asked = null, named = null;
        IReadOnlyList<string>? offered = null;
        var answered = LibraryImportBatch.Run(Lib, [patch], bspMenu: (name, text, options) => { named = name; asked = text; offered = options; return 0; });
        Assert.Single(answered.Imported);
        Assert.Equal("Prism Mini.bsp", named);
        Assert.Equal("Pick a build:", asked);
        Assert.Equal(["Release ROM", "Debug ROM"], offered);
        Assert.Equal(0x55, File.ReadAllBytes(Path.Combine(Lib, answered.Imported[0].LibraryFileName))[0x4000]);
    }

    [Fact]
    public void AnEmptyBspFileIsNotAPatchAndABrokenOneIsAPlainLine()
    {
        AddOfficial("a.gb", GbRom("A", 0x01), "Game A");
        Assert.False(HackPatching.IsPatchFile(WritePatch("empty.bsp", [])));
        var broken = HackPatching.Apply(Lib, WritePatch("broken.bsp", [0xc0]));
        Assert.Equal(HackPatchStatus.BadPatch, broken.Status);
        Assert.Contains("broken.bsp", broken.Message);
        Assert.Single(new LibraryImporter(Lib).ReadManifest());
    }

    /// <summary>V183-4: an xdelta that copies the whole of <paramref name="source"/> but writes <paramref name="value"/> at <paramref name="at"/>.</summary>
    private static byte[] XdeltaPoke(byte[] source, int at, byte value, bool adler = true)
    {
        var target = (byte[])source.Clone();
        target[at] = value;
        var win = new VcdiffTestEncoder.Win(target).FromSource(0, source.Length)
            .Copy(0, at, 0)
            .Add([value])
            .Copy(0, source.Length - at - 1, [.. VcdiffTestEncoder.Var(at + 1)]);
        if (adler)
        {
            win.Adler();
        }

        return VcdiffTestEncoder.Build([win], hdr: 4, afterHdr: VcdiffTestEncoder.AppHeader("base.gb//hack.gb/"));
    }

    [Fact]
    public void AnXdeltaPatchFindsAGameBigEnoughAndShelvesALinkedHack()
    {
        var rom = GbRom("CRYSTAL", 0x11);
        var baseEntry = AddOfficial("crystal.gb", rom, "Pokémon Crystal Version");
        var patch = WritePatch("Crystal Plus.xdelta", XdeltaPoke(rom, 0x4000, 0x77));

        Assert.True(HackPatching.IsPatchFile(patch));
        Assert.True(HackPatching.IsPatchFile(WritePatch("Other.xdelta3", XdeltaPoke(rom, 0x10, 1))));
        Assert.True(HackPatching.IsPatchFile(WritePatch("Third.vcdiff", XdeltaPoke(rom, 0x10, 1))));
        var result = HackPatching.Apply(Lib, patch);

        Assert.Equal(HackPatchStatus.Patched, result.Status);
        Assert.Equal(baseEntry.Sha256, result.Entry!.BaseSha256);
        Assert.Equal(0x77, File.ReadAllBytes(Path.Combine(Lib, result.Entry.LibraryFileName))[0x4000]);
        Assert.Null(result.Warning);
    }

    [Fact]
    public void AnXdeltaPatchAsksWhichGameWhenSeveralAreBigEnoughAndSkipsTheSmallOnes()
    {
        var rom = GbRom("CRYSTAL", 0x11);
        var small = new byte[0x4000];
        AddOfficial("tiny.gb", small, "Tiny Game");
        AddOfficial("crystal.gb", rom, "Pokémon Crystal Version");
        var other = AddOfficial("silver.gb", GbRom("SILVER", 0x22), "Pokémon Silver Version");
        var patch = WritePatch("Crystal Plus.xdelta", XdeltaPoke(rom, 0x4000, 0x77));
        var offered = new List<string>();

        var none = HackPatching.Apply(Lib, patch);
        var result = HackPatching.Apply(Lib, patch, chooseBase: (_, games) =>
        {
            offered.AddRange(games.Select(g => g.Title));
            return games.First(g => g.Title.Contains("Crystal", StringComparison.Ordinal));
        });

        Assert.Equal(HackPatchStatus.BaseNotChosen, none.Status);
        Assert.Equal(["Pokémon Crystal Version", "Pokémon Silver Version"], offered.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(HackPatchStatus.Patched, result.Status);
        Assert.NotEqual(other.Sha256, result.Entry!.BaseSha256);
    }

    [Fact]
    public void AnXdeltaPatchBiggerThanEveryGameSaysSoAndAddsNothing()
    {
        var rom = GbRom("CRYSTAL", 0x11);
        AddOfficial("crystal.gb", rom, "Pokémon Crystal Version");
        var bigger = new byte[0x10000];
        rom.CopyTo(bigger, 0);

        var result = HackPatching.Apply(Lib, WritePatch("Big.xdelta", XdeltaPoke(bigger, 0x100, 0x55)));

        Assert.Equal(HackPatchStatus.WrongBase, result.Status);
        Assert.Contains("big enough", result.Message);
        Assert.Single(new LibraryImporter(Lib).ReadManifest());
    }

    [Fact]
    public void AnXdeltaMadeForAnotherVersionFailsItsSumAndIsAppliedAnywayOnlyWhenAsked()
    {
        var (have, made) = OtherRevision();
        var patch = WritePatch("Crystal Plus.xdelta", XdeltaPoke(made, 0x4000, 0x77));

        var refused = HackPatching.Apply(Lib, patch);
        Assert.Equal(HackPatchStatus.WrongBase, refused.Status);
        Assert.Contains("checks failed", refused.Message);
        var asked = new List<PatchMismatch>();
        var declined = HackPatching.Apply(Lib, patch, applyAnyway: m => { asked.Add(m); return false; });
        Assert.Equal(HackPatchStatus.WrongBase, declined.Status);
        Assert.Equal(have.Sha256, Assert.Single(asked).Base.Sha256);
        Assert.Single(new LibraryImporter(Lib).ReadManifest());

        var forced = HackPatching.Apply(Lib, patch, applyAnyway: _ => true);

        Assert.Equal(HackPatchStatus.Patched, forced.Status);
        Assert.NotNull(forced.Warning);
        Assert.Contains("different version", forced.Message);
        var stored = File.ReadAllBytes(Path.Combine(Lib, forced.Entry!.LibraryFileName));
        Assert.Equal(0x77, stored[0x4000]);
        Assert.Equal(0x11 ^ 0x5A, stored[0x7000]);

        // A Studio patch is never applied anyway.
        var studio = HackPatching.Apply(Lib, WritePatch("Studio.xdelta", XdeltaPoke(made, 0x4001, 0x66)), expectedResultSha1: "00",
            applyAnyway: _ => throw new InvalidOperationException("must not ask"));
        Assert.Equal(HackPatchStatus.WrongBase, studio.Status);
    }

    [Fact]
    public void AnXdeltaThatIsCompressedOrBrokenIsAPlainBadPatchLine()
    {
        var rom = GbRom("CRYSTAL", 0x11);
        AddOfficial("crystal.gb", rom, "Pokémon Crystal Version");
        var lzma = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win([1]).Add([1])], hdr: 1, afterHdr: [2]);

        var compressed = HackPatching.Apply(Lib, WritePatch("Lzma.xdelta", lzma));
        var cut = XdeltaPoke(rom, 0x10, 1);
        var broken = HackPatching.Apply(Lib, WritePatch("Cut.xdelta", cut[..(cut.Length - 5)]));

        Assert.Equal(HackPatchStatus.BadPatch, compressed.Status);
        Assert.Contains("LZMA", compressed.Message);
        Assert.Contains("Lzma.xdelta", compressed.Message);
        Assert.Equal(HackPatchStatus.BadPatch, broken.Status);
        Assert.Single(new LibraryImporter(Lib).ReadManifest());
    }

    /// <summary>V200-19 G2 (skeptic finding 1): a per-file throw outside IO (here ArgumentException from the "Apply anyway" question)
    /// skips that file with a reason; the batch still ends with its summary and the games after it are still added.</summary>
    [Theory]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(System.Security.SecurityException))]
    public void AFileThatThrowsANonIoErrorIsSkippedAndTheBatchStillEndsWithItsSummary(Type error)
    {
        var (_, made) = OtherRevision();
        var patch = WritePatch("Crystal Plus.ups", Ups(made, 0x4000, 0x77));
        var red = WritePatch("red.gb", GbRom("POKEMON RED", 0x22));
        var errors = new List<string>();

        var summary = LibraryImportBatch.Run(Lib, [patch, red], errors.Add,
            applyAnyway: _ => throw (Exception)Activator.CreateInstance(error, "odd answer")!);

        Assert.Equal(LibraryImportBatch.Reasons.CopyFailed, summary.Files.Single(f => f.Path == patch).Reason);
        Assert.Single(summary.Imported);
        Assert.Null(summary.Files.Single(f => f.Path == red).Reason);
        Assert.Contains(errors, e => e.Contains("odd answer", StringComparison.Ordinal));
    }
}
