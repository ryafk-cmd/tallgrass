using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V12-5: "Update" on a hack tile re-applies a newer patch to the verified base, keeps the old version side by
/// side, backs up the save first, carries it across only when saves are compatible (or the user agrees), and rolls back in
/// one step. Synthetic Game Boy ROMs and one-byte UPS patches, as in <see cref="HackPatchingTests"/>.</summary>
public class HackUpdatesTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 16, 0, 0, TimeSpan.FromHours(10));
    private readonly string _work = Directory.CreateTempSubdirectory("tallgrass-hackupdate-").FullName;
    private readonly byte[] _crystal = GbRom("CRYSTAL", 0x11);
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

    private LibraryEntry AddOfficial(string fileName, byte[] rom, string title)
    {
        var dir = Path.Combine(Lib, "GameBoy");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, fileName);
        File.WriteAllBytes(path, rom);
        var entry = new LibraryEntry(GameSystem.GameBoy, title, "", "USA/Europe", 2, Path.Combine("GameBoy", fileName),
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom)), DateTimeOffset.UtcNow, fileName);
        var manifest = Path.Combine(Lib, "library.json");
        var all = new List<LibraryEntry>(File.Exists(manifest) ? new LibraryImporter(Lib).ReadManifest() : []) { entry };
        VersionedJson.Write(manifest, all);
        return entry;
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

    /// <summary>A UPS patch that sets byte <paramref name="at"/> of <paramref name="source"/> to <paramref name="value"/>.</summary>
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

    private static string Record(string id, string name, string version, byte[] patch, byte[] baseRom, string savesFrom = "") =>
        $$"""
          { "id": "{{id}}", "name": "{{name}}", "version": "{{version}}", "patchFormat": "ups", "patchSha1": "{{RomHashes.Sha1Hex(patch)}}",
            "baseGame": { "name": "Pokemon - Crystal Version (USA, Europe)", "crc32": "{{RomHashes.Crc32Hex(baseRom)}}", "sha1": "{{RomHashes.Sha1Hex(baseRom)}}" }
            {{(savesFrom.Length > 0 ? $", \"savesFrom\": [{savesFrom}]" : "")}} }
          """;

    private static HackCatalogue Catalogue(params string[] records) => HackCatalogue.Parse("[" + string.Join(",", records) + "]");

    private string Rom(LibraryEntry e) => Path.Combine(Lib, e.LibraryFileName);

    private string Sav(LibraryEntry e) => LibrarySavePaths.BatterySavePath(Lib, e);

    /// <summary>The base game, version 1.0 of a hack installed from a patch, and a played save (plus a save state) for it.</summary>
    private (LibraryEntry Base, LibraryEntry V1, byte[] V1Patch) InstallPlayedV1(HackCatalogue? catalogue = null)
    {
        var baseEntry = AddOfficial("crystal.gb", _crystal, "Pokémon Crystal Version");
        var v1Patch = Ups(_crystal, 0x4000, 0x77);
        var v1 = HackPatching.Apply(Lib, WritePatch("Hack 1.0.ups", v1Patch), catalogue: catalogue ?? HackCatalogue.Empty).Entry!;
        File.WriteAllBytes(Sav(v1), [1, 2, 3, 4]);
        File.WriteAllBytes(LibrarySavePaths.RtcStatePath(Lib, v1), [9]);
        Directory.CreateDirectory(LibrarySavePaths.SaveStateFolder(Lib, v1));
        File.WriteAllBytes(Path.Combine(LibrarySavePaths.SaveStateFolder(Lib, v1), "auto.state"), [5]);
        return (baseEntry, v1, v1Patch);
    }

    [Fact]
    public void UpdateAppliesTheNewPatchToTheSameBaseAndKeepsTheOldVersionBesideItHiddenFromTheShelves()
    {
        var (baseEntry, v1, _) = InstallPlayedV1();
        var v2Patch = WritePatch("Hack 2.0.ups", Ups(_crystal, 0x4001, 0x55));

        var result = HackUpdates.Update(Lib, v1, v2Patch, catalogue: HackCatalogue.Empty, clock: () => Now);

        Assert.Equal(HackUpdateStatus.Updated, result.Status);
        var v2 = result.Entry!;
        Assert.Equal(v1.Sha256, v2.PreviousSha256);
        Assert.Equal(baseEntry.Sha256, v2.BaseSha256);
        Assert.True(v2.IsHack);
        var bytes = File.ReadAllBytes(Rom(v2));
        Assert.Equal(0x55, bytes[0x4001]);
        Assert.Equal(0x11, bytes[0x4000]); // built from the base, not on top of the old hack
        Assert.True(File.Exists(Rom(v1)));

        var manifest = new LibraryImporter(Lib).ReadManifest();
        Assert.Equal(3, manifest.Count);
        Assert.DoesNotContain(HackUpdates.Current(manifest), e => e.Sha256 == v1.Sha256);
        var shelf = LibraryWindowController.Load(Lib, _ => { }).Shelves.Single().Games;
        Assert.Equal(new[] { v2.Sha256, baseEntry.Sha256 }.Order(), shelf.Select(e => e.Sha256).Order());
    }

    [Fact]
    public void TheOldSaveIsBackedUpBeforeTheUpdateAndItsOwnFilesAreNeverTouched()
    {
        var (_, v1, _) = InstallPlayedV1();

        var result = HackUpdates.Update(Lib, v1, WritePatch("Hack 2.0.ups", Ups(_crystal, 0x4001, 0x55)), catalogue: HackCatalogue.Empty, clock: () => Now);

        var backup = result.BackupFolder!;
        Assert.StartsWith(Path.Combine(Lib, HackUpdates.BackupFolderName), backup);
        Assert.Contains("2026-09-30 160000", backup);
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Path.Combine(backup, Path.GetFileName(Sav(v1)))));
        Assert.Equal([5], File.ReadAllBytes(Path.Combine(backup, Path.GetFileName(LibrarySavePaths.SaveStateFolder(Lib, v1)), "auto.state")));
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Sav(v1)));
    }

    [Fact]
    public void ASaveTheAuthorMarksCompatibleIsCarriedAcrossWithoutAskingButSaveStatesNeverAre()
    {
        var v1Patch = Ups(_crystal, 0x4000, 0x77);
        var v2Bytes = Ups(_crystal, 0x4001, 0x55);
        var catalogue = Catalogue(
            Record("hack", "Pokémon Hack", "1.0", v1Patch, _crystal),
            Record("hack", "Pokémon Hack", "2.0", v2Bytes, _crystal, "\"v1.0\""));
        var (_, v1, _) = InstallPlayedV1(catalogue);
        Assert.Equal("Pokémon Hack 1.0", v1.Title);

        var result = HackUpdates.Update(Lib, v1, WritePatch("Hack 2.0.ups", v2Bytes),
            (_, _) => throw new InvalidOperationException("must not ask"), catalogue, () => Now);

        Assert.Equal(HackUpdateStatus.Updated, result.Status);
        Assert.Equal(SaveVerdict.Compatible, result.Verdict);
        Assert.True(result.SaveCarried);
        var v2 = result.Entry!;
        Assert.Equal("Pokémon Hack 2.0", v2.Title);
        Assert.Equal("hack", v2.HackId);
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Sav(v2)));
        Assert.Equal([9], File.ReadAllBytes(LibrarySavePaths.RtcStatePath(Lib, v2)));
        Assert.False(Directory.Exists(LibrarySavePaths.SaveStateFolder(Lib, v2)));
        Assert.Contains("save came across", result.Message);
    }

    [Fact]
    public void ASaveTheAuthorSaysDoesNotCarryIsOnlyCopiedWhenTheUserAgrees()
    {
        var v1Patch = Ups(_crystal, 0x4000, 0x77);
        var v2Bytes = Ups(_crystal, 0x4001, 0x55);
        var catalogue = Catalogue(
            Record("hack", "Pokémon Hack", "1.0", v1Patch, _crystal),
            Record("hack", "Pokémon Hack", "2.0", v2Bytes, _crystal, "\"1.5\""));
        var (_, v1, _) = InstallPlayedV1(catalogue);
        SaveVerdict? asked = null;

        var declined = HackUpdates.Update(Lib, v1, WritePatch("Hack 2.0.ups", v2Bytes), (v, _) => { asked = v; return false; }, catalogue, () => Now);

        Assert.Equal(SaveVerdict.Incompatible, asked);
        Assert.False(declined.SaveCarried);
        Assert.False(File.Exists(Sav(declined.Entry!)));
        Assert.Contains("do not work", declined.Message);
        Assert.Contains("starts fresh", declined.Message);
    }

    [Fact]
    public void AnUnknownSaveIsCarriedWhenTheUserSaysYesAndLeftBehindWithNoOneToAsk()
    {
        var (_, v1, _) = InstallPlayedV1();
        var patch = WritePatch("Hack 2.0.ups", Ups(_crystal, 0x4001, 0x55));

        var nobody = HackUpdates.Update(Lib, v1, patch, catalogue: HackCatalogue.Empty, clock: () => Now);
        Assert.Equal(SaveVerdict.Unknown, nobody.Verdict);
        Assert.False(nobody.SaveCarried);
        Assert.Contains("not known", nobody.Message);

        HackUpdates.RollBack(Lib, nobody.Entry!, () => Now.AddMinutes(1));
        var yes = HackUpdates.Update(Lib, v1, patch, (_, _) => true, HackCatalogue.Empty, () => Now.AddMinutes(2));
        Assert.True(yes.SaveCarried);
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Sav(yes.Entry!)));
    }

    [Fact]
    public void AHackWithNoSaveUpdatesWithoutABackupOrAQuestion()
    {
        AddOfficial("crystal.gb", _crystal, "Pokémon Crystal Version");
        var v1 = HackPatching.Apply(Lib, WritePatch("Hack 1.0.ups", Ups(_crystal, 0x4000, 0x77)), catalogue: HackCatalogue.Empty).Entry!;

        var result = HackUpdates.Update(Lib, v1, WritePatch("Hack 2.0.ups", Ups(_crystal, 0x4001, 0x55)),
            (_, _) => throw new InvalidOperationException("must not ask"), HackCatalogue.Empty, () => Now);

        Assert.Equal(HackUpdateStatus.Updated, result.Status);
        Assert.Null(result.BackupFolder);
        Assert.False(result.SaveCarried);
    }

    [Fact]
    public void TheSamePatchAgainChangesNothing()
    {
        var (_, v1, v1Patch) = InstallPlayedV1();

        var result = HackUpdates.Update(Lib, v1, WritePatch("again.ups", v1Patch), catalogue: HackCatalogue.Empty, clock: () => Now);

        Assert.Equal(HackUpdateStatus.SameVersion, result.Status);
        Assert.Equal(2, new LibraryImporter(Lib).ReadManifest().Count);
        Assert.False(Directory.Exists(Path.Combine(Lib, HackUpdates.BackupFolderName)));
    }

    [Fact]
    public void APatchForAnotherGameIsRefusedAndNothingChanges()
    {
        var (_, v1, _) = InstallPlayedV1();
        var gold = GbRom("GOLD", 0x33);
        AddOfficial("gold.gb", gold, "Pokémon Gold Version");

        var result = HackUpdates.Update(Lib, v1, WritePatch("gold hack.ups", Ups(gold, 0x10, 1)), catalogue: HackCatalogue.Empty, clock: () => Now);

        Assert.Equal(HackUpdateStatus.WrongBase, result.Status);
        Assert.Contains("built on Pokémon Crystal", result.Message);
        Assert.Equal(3, new LibraryImporter(Lib).ReadManifest().Count);
        Assert.False(Directory.Exists(Path.Combine(Lib, HackUpdates.BackupFolderName)));
    }

    [Fact]
    public void APatchTheCatalogueKnowsAsAnotherHackIsRefused()
    {
        var v1Patch = Ups(_crystal, 0x4000, 0x77);
        var other = Ups(_crystal, 0x4001, 0x55);
        var catalogue = Catalogue(
            Record("hack", "Pokémon Hack", "1.0", v1Patch, _crystal),
            Record("other", "Pokémon Other", "3.0", other, _crystal));
        var (_, v1, _) = InstallPlayedV1(catalogue);

        var result = HackUpdates.Update(Lib, v1, WritePatch("other.ups", other), catalogue: catalogue, clock: () => Now);

        Assert.Equal(HackUpdateStatus.DifferentHack, result.Status);
        Assert.Contains("Pokémon Other 3.0", result.Message);
    }

    [Fact]
    public void AVersionTheCatalogueDoesNotListKeepsItsHackButIsNotMistakenForTheListedVersion()
    {
        var v1Patch = Ups(_crystal, 0x4000, 0x77);
        var other = Ups(_crystal, 0x4002, 0x44);
        var v3Bytes = Ups(_crystal, 0x4003, 0x33);
        var catalogue = Catalogue(
            Record("hack", "Pokémon Hack", "1.0", v1Patch, _crystal),
            Record("hack", "Pokémon Hack", "3.0", v3Bytes, _crystal, "\"1.0\""),
            Record("other", "Pokémon Other", "3.0", other, _crystal));
        var (_, v1, _) = InstallPlayedV1(catalogue);
        var v2 = HackUpdates.Update(Lib, v1, WritePatch("Pokémon Hack 2.0.ups", Ups(_crystal, 0x4001, 0x55)), catalogue: catalogue, clock: () => Now).Entry!;
        Assert.Equal("hack", v2.HackId);
        Assert.Equal("Pokémon Hack 2.0", v2.Title);

        Assert.Equal(HackUpdateStatus.DifferentHack, HackUpdates.Update(Lib, v2, WritePatch("other.ups", other), catalogue: catalogue).Status);

        // 3.0 carries saves from 1.0, but the installed version is 2.0, which the catalogue says nothing about.
        var v3 = HackUpdates.Update(Lib, v2, WritePatch("v3.ups", v3Bytes), catalogue: catalogue, clock: () => Now);
        Assert.Equal(SaveVerdict.Unknown, v3.Verdict);
    }

    [Fact]
    public void AMissingPatchFileIsAPlainLineAndNothingChanges()
    {
        var (_, v1, _) = InstallPlayedV1();
        var before = new LibraryImporter(Lib).ReadManifest().Count;

        var result = HackUpdates.Update(Lib, v1, Path.Combine(_work, "nowhere", "Hack 2.0.ups"), catalogue: HackCatalogue.Empty);

        Assert.Equal(HackUpdateStatus.BadPatch, result.Status);
        Assert.Contains("could not be read", result.Message);
        Assert.Equal(before, new LibraryImporter(Lib).ReadManifest().Count);
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Sav(v1)));
    }

    [Fact]
    public void SaveStatesLeftBehindWithNoInGameSaveAreMentioned()
    {
        var (_, v1, _) = InstallPlayedV1();
        File.Delete(Sav(v1));

        var result = HackUpdates.Update(Lib, v1, WritePatch("Hack 2.0.ups", Ups(_crystal, 0x4001, 0x55)), catalogue: HackCatalogue.Empty, clock: () => Now);

        Assert.Equal(HackUpdateStatus.Updated, result.Status);
        Assert.Contains("save states stay with the old version", result.Message);
    }

    [Fact]
    public void ABaseWhoseFileChangedOrLeftTheLibraryIsNotTrusted()
    {
        var (baseEntry, v1, _) = InstallPlayedV1();
        var patch = WritePatch("Hack 2.0.ups", Ups(_crystal, 0x4001, 0x55));
        var changed = (byte[])_crystal.Clone();
        changed[0x10] ^= 0xFF;
        File.WriteAllBytes(Rom(baseEntry), changed);

        Assert.Equal(HackUpdateStatus.BaseChanged, HackUpdates.Update(Lib, v1, patch, catalogue: HackCatalogue.Empty).Status);

        VersionedJson.Write(Path.Combine(Lib, "library.json"), new LibraryImporter(Lib).ReadManifest().Where(e => e.IsHack).ToList());
        Assert.Equal(HackUpdateStatus.BaseMissing, HackUpdates.Update(Lib, v1, patch, catalogue: HackCatalogue.Empty).Status);
    }

    [Fact]
    public void OfficialGamesAndHacksAddedAsReadyMadeRomsHaveNothingToUpdateFrom()
    {
        var baseEntry = AddOfficial("crystal.gb", _crystal, "Pokémon Crystal Version");
        var patch = WritePatch("Hack 2.0.ups", Ups(_crystal, 0x4001, 0x55));

        Assert.Equal(HackUpdateStatus.NotAPatchedHack, HackUpdates.Update(Lib, baseEntry, patch).Status);
        Assert.Equal(HackUpdateStatus.NotAPatchedHack, HackUpdates.Update(Lib, baseEntry with { IsHack = true }, patch).Status);
    }

    [Fact]
    public void RollBackBringsTheOldVersionAndItsUntouchedSaveBackAndKeepsTheNewerOneAside()
    {
        var (baseEntry, v1, _) = InstallPlayedV1();
        var v2 = HackUpdates.Update(Lib, v1, WritePatch("Hack 2.0.ups", Ups(_crystal, 0x4001, 0x55)), (_, _) => true, HackCatalogue.Empty, () => Now).Entry!;
        File.WriteAllBytes(Sav(v2), [7, 7]); // played on the new version

        var result = HackUpdates.RollBack(Lib, v2, () => Now.AddHours(1));

        Assert.Equal(RollBackStatus.RolledBack, result.Status);
        Assert.Equal(v1.Sha256, result.Restored!.Sha256);
        Assert.Contains("rolled back", result.KeptFolder);
        Assert.Equal([7, 7], File.ReadAllBytes(Path.Combine(result.KeptFolder!, Path.GetFileName(Sav(v2)))));
        Assert.True(File.Exists(Path.Combine(result.KeptFolder!, Path.GetFileName(Rom(v2)))));
        Assert.False(File.Exists(Rom(v2)));
        Assert.False(File.Exists(Sav(v2)));
        Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Sav(v1)));
        var shelf = LibraryWindowController.Load(Lib, _ => { }).Shelves.Single().Games;
        Assert.Equal(new[] { v1.Sha256, baseEntry.Sha256 }.Order(), shelf.Select(e => e.Sha256).Order());
        Assert.Equal(RollBackStatus.NothingToRollBack, HackUpdates.RollBack(Lib, result.Restored).Status);
    }

    [Fact]
    public void TwoUpdatesInARowRollBackOneStepAtATime()
    {
        var (_, v1, _) = InstallPlayedV1();
        var v2 = HackUpdates.Update(Lib, v1, WritePatch("Hack 2.0.ups", Ups(_crystal, 0x4001, 0x55)), catalogue: HackCatalogue.Empty, clock: () => Now).Entry!;
        var v3 = HackUpdates.Update(Lib, v2, WritePatch("Hack 3.0.ups", Ups(_crystal, 0x4002, 0x66)), catalogue: HackCatalogue.Empty, clock: () => Now).Entry!;

        Assert.Equal(v3.Sha256, Assert.Single(HackUpdates.Current(new LibraryImporter(Lib).ReadManifest()), e => e.IsHack).Sha256);
        Assert.Equal(v2.Sha256, HackUpdates.RollBack(Lib, v3, () => Now).Restored!.Sha256);
        Assert.Equal(v1.Sha256, HackUpdates.RollBack(Lib, v2, () => Now).Restored!.Sha256);
        Assert.Equal(v1.Sha256, Assert.Single(HackUpdates.Current(new LibraryImporter(Lib).ReadManifest()), e => e.IsHack).Sha256);
    }

    [Fact]
    public void ReapplyingAVersionKeptForRollBackPointsToRollBackInstead()
    {
        var (_, v1, v1Patch) = InstallPlayedV1();
        var v2 = HackUpdates.Update(Lib, v1, WritePatch("Hack 2.0.ups", Ups(_crystal, 0x4001, 0x55)), catalogue: HackCatalogue.Empty, clock: () => Now).Entry!;

        var result = HackUpdates.Update(Lib, v2, WritePatch("old.ups", v1Patch), catalogue: HackCatalogue.Empty, clock: () => Now);

        Assert.Equal(HackUpdateStatus.AlreadyInLibrary, result.Status);
        Assert.Contains("Roll back", result.Message);
    }

    [Theory]
    [InlineData("3.1", "3.0,3.1", SaveVerdict.Compatible)]
    [InlineData("v3.1", "3.1", SaveVerdict.Compatible)]
    [InlineData("2.5", "3.0,3.1", SaveVerdict.Incompatible)]
    [InlineData("2.5", "", SaveVerdict.Unknown)]
    [InlineData("unknown (as supplied)", "3.0", SaveVerdict.Unknown)]
    public void VerdictFollowsWhatTheNewVersionSaysAboutOlderSaves(string oldVersion, string savesFrom, SaveVerdict expected)
    {
        var baseGame = new HackBase("Pokemon - FireRed Version (USA)", "DD88761C", "");
        var from = new HackRecord("gaia", "Pokemon Gaia", oldVersion, null, "GBA", "ups", new string('a', 40), baseGame);
        var to = new HackRecord("gaia", "Pokemon Gaia", "3.2", null, "GBA", "ups", new string('b', 40), baseGame, null,
            savesFrom.Length == 0 ? null : savesFrom.Split(','));

        Assert.Equal(expected, HackUpdates.Verdict(from, to));
        Assert.Equal(SaveVerdict.Unknown, HackUpdates.Verdict(null, to));
    }

    [Fact]
    public void TheBuiltInCatalogueCarriesGaiasSaveNote()
    {
        var gaia = HackCatalogue.ForLibrary(_work).FindById("gaia")!;
        Assert.Equal(["3.0", "3.1"], gaia.SavesFromList);
    }
}
