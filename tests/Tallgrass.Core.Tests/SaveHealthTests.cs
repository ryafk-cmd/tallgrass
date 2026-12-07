using System.IO.Compression;
using System.Security.Cryptography;
using PKHeX.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V114-2: SaveHealth.Check/Scan are read-only, Repair backs up first, reads back and refuses a running game.</summary>
public class SaveHealthTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-savehealth-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static SaveFile? L1(byte[] b) => new SAV1(b, LanguageID.English, GameVersion.RD);

    private static SaveFile? L2(byte[] b) => new SAV2(b, LanguageID.English, GameVersion.GD);

    private static SaveFile? EitherGen(byte[] b) => L1((byte[])b.Clone()) is { ChecksumsValid: true } ? L1(b) : L2((byte[])b.Clone()) is { ChecksumsValid: true } ? L2(b) : L1(b);

    private string P(params string[] parts) => Path.Combine([_root, .. parts]);

    private static byte[] Gen1Bytes()
    {
        var sav = new SAV1(LanguageID.English, GameVersion.RD) { OT = "RED" };
        return sav.Write(BinaryExportSetting.None).ToArray();
    }

    private static byte[] Gen2Bytes()
    {
        var sav = new SAV2(LanguageID.English, GameVersion.GD) { OT = "GOLD" };
        return sav.Write(BinaryExportSetting.None).ToArray();
    }

    private string Put(string name, byte[] bytes)
    {
        var path = P(name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public void HealthyGen1AndGen2SavesAreOk()
    {
        var one = SaveHealth.Check(Put("red.sav", Gen1Bytes()), L1);
        var two = SaveHealth.Check(Put("gold.sav", Gen2Bytes()), L2);

        Assert.Equal(SaveHealthState.Ok, one.State);
        Assert.False(one.CanRepair);
        Assert.False(one.IsProblem);
        Assert.Equal(SaveHealthState.Ok, two.State);
    }

    [Theory]
    [InlineData(1, 0x2800)]
    [InlineData(2, 0x2100)]
    public void FlippedByteInChecksummedRegionIsChecksumBadAndRepairable(int gen, int offset)
    {
        var bytes = gen == 1 ? Gen1Bytes() : Gen2Bytes();
        bytes[offset] ^= 0x5A;
        var path = Put("bad.sav", bytes);

        var report = SaveHealth.Check(path, gen == 1 ? L1 : L2);

        Assert.Equal(SaveHealthState.ChecksumBad, report.State);
        Assert.True(report.CanRepair);
        Assert.True(report.IsProblem);
        Assert.Contains("checksum", report.Line);
    }

    [Theory]
    [InlineData(1, 0x2800)]
    [InlineData(2, 0x2100)]
    public void RepairBacksUpFixesAndReadsBack(int gen, int offset)
    {
        var bytes = gen == 1 ? Gen1Bytes() : Gen2Bytes();
        bytes[offset] ^= 0x5A;
        var path = Put("bad.sav", bytes);
        var before = Hash(path);
        var history = new SaveHistory(P("bad.history"));

        var result = SaveHealth.Repair(path, history, null, gen == 1 ? L1 : L2);

        Assert.True(result.Ok, result.Message);
        Assert.NotNull(result.Backup);
        Assert.Single(history.ListVersions());
        Assert.Equal(before, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(P("bad.history"), result.Backup!.FileName)))));
        Assert.NotEqual(before, Hash(path));
        Assert.Equal(bytes.Length, new FileInfo(path).Length);
        Assert.Equal(SaveHealthState.Ok, SaveHealth.Check(path, gen == 1 ? L1 : L2).State);
    }

    [Fact]
    public void CheckAndScanNeverChangeTheFile()
    {
        var bytes = Gen1Bytes();
        bytes[0x2800] ^= 0x01;
        var path = Put("red.sav", bytes);
        File.SetLastWriteTimeUtc(path, new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        var hash = Hash(path);
        var stamp = File.GetLastWriteTimeUtc(path);

        SaveHealth.Check(path, L1);
        SaveHealth.Scan(_root, L1);

        Assert.Equal(hash, Hash(path));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
        Assert.False(Directory.Exists(P("red.history")));
    }

    [Fact]
    public void RepairIsRefusedWhileTheGameRunsAndTouchesNothing()
    {
        var bytes = Gen1Bytes();
        bytes[0x2800] ^= 0x01;
        var path = Put("red.sav", bytes);
        var hash = Hash(path);
        var history = new SaveHistory(P("red.history"));

        var result = SaveHealth.Repair(path, history, () => true);

        Assert.False(result.Ok);
        Assert.Null(result.Backup);
        Assert.Contains("Close the game", result.Message);
        Assert.Equal(hash, Hash(path));
        Assert.Empty(history.ListVersions());
    }

    [Fact]
    public void RepairOfAHealthySaveChangesNothing()
    {
        var path = Put("red.sav", Gen1Bytes());
        var hash = Hash(path);
        var history = new SaveHistory(P("red.history"));

        var result = SaveHealth.Repair(path, history, null, L1);

        Assert.False(result.Ok);
        Assert.Contains("Nothing to repair", result.Message);
        Assert.Equal(hash, Hash(path));
        Assert.Empty(history.ListVersions());
    }

    [Fact]
    public void RepairThatReadsBackBadPutsTheOriginalBack()
    {
        var bytes = Gen1Bytes();
        bytes[0x2800] ^= 0x01;
        var path = Put("red.sav", bytes);
        var hash = Hash(path);
        var history = new SaveHistory(P("red.history"));
        var real = (Func<byte[], SaveFile?>)L1;
        var calls = 0;

        // The first two loads (check, repair) are real; the read-back load gets bytes with the checksum broken again.
        SaveFile? Loader(byte[] b)
        {
            calls++;
            if (calls >= 3)
            {
                b[0x2800] ^= 0x33;
            }

            return real(b);
        }

        var result = SaveHealth.Repair(path, history, null, Loader);

        Assert.False(result.Ok);
        Assert.Contains("put back", result.Message);
        Assert.Equal(hash, Hash(path));
        Assert.Single(history.ListVersions());
    }

    [Fact]
    public void BlankFileIsNotAProblem()
    {
        var zeros = SaveHealth.Check(Put("zero.sav", new byte[0x8000]));
        var ones = SaveHealth.Check(Put("ff.sav", Enumerable.Repeat((byte)0xFF, 0x8000).ToArray()));

        Assert.Equal(SaveHealthState.Blank, zeros.State);
        Assert.Equal(SaveHealthState.Blank, ones.State);
        Assert.False(zeros.IsProblem);
        Assert.False(ones.IsProblem);
    }

    [Fact]
    public void WrongSizeEmptyAndNoiseAreProblems()
    {
        var rng = new Random(7);
        var garbage = new byte[100];
        rng.NextBytes(garbage);
        var noise = new byte[0x8000];
        rng.NextBytes(noise);

        var wrong = SaveHealth.Check(Put("g.sav", garbage));
        var empty = SaveHealth.Check(Put("e.sav", []));
        var noisy = SaveHealth.Check(Put("n.sav", noise));

        Assert.Equal(SaveHealthState.WrongSize, wrong.State);
        Assert.Equal(SaveHealthState.Unreadable, empty.State);
        Assert.Equal(SaveHealthState.Unreadable, noisy.State);
        Assert.All(new[] { wrong, empty, noisy }, r =>
        {
            Assert.True(r.IsProblem);
            Assert.False(r.CanRepair);
        });
    }

    [Fact]
    public void MissingFileIsUnreadableNotAThrow()
    {
        var report = SaveHealth.Check(P("nothing.sav"));
        Assert.Equal(SaveHealthState.Unreadable, report.State);
    }

    [Fact]
    public void ThreeDsPackIsOkWithAMainSaveAndUnreadableWithout()
    {
        var good = P("pokemon.3dsave");
        using (var z = ZipFile.Open(good, ZipArchiveMode.Create))
        {
            using var s = z.CreateEntry("Nintendo 3DS/0/0/title/00040000/00164800/data/00000001/main").Open();
            s.Write([1, 2, 3, 4]);
        }

        var empty = P("empty.3dsave");
        using (var z = ZipFile.Open(empty, ZipArchiveMode.Create))
        {
            using var s = z.CreateEntry("readme.txt").Open();
            s.Write([1]);
        }

        var notZip = Put("broken.3dsave", [1, 2, 3]);

        Assert.Equal(SaveHealthState.Ok, SaveHealth.Check(good).State);
        Assert.Equal(SaveHealthState.Unreadable, SaveHealth.Check(empty).State);
        Assert.Equal(SaveHealthState.Unreadable, SaveHealth.Check(notZip).State);
    }

    [Fact]
    public void RepairOnA3DsPackIsRefused()
    {
        var path = P("pokemon.3dsave");
        using (var z = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            z.CreateEntry("readme.txt").Open().Dispose();
        }

        var hash = Hash(path);
        var result = SaveHealth.Repair(path, new SaveHistory(P("h")));

        Assert.False(result.Ok);
        Assert.Equal(hash, Hash(path));
    }

    [Fact]
    public void ScanReadsEveryGameInTheLibraryManifestAndSkipsGamesWithoutASave()
    {
        var entries = new List<LibraryEntry>
        {
            new(GameSystem.GameBoy, "Red", "DMG-APAE", "USA", 1, "red.gb", "a", DateTimeOffset.UnixEpoch, "red.zip"),
            new(GameSystem.GameBoy, "Gold", "DMG-AAUE", "USA", 2, "gold.gbc", "b", DateTimeOffset.UnixEpoch, "gold.zip"),
            new(GameSystem.Nintendo3DS, "Sun", "CTR-BNDE", "USA", 7, "sun.3ds", "c", DateTimeOffset.UnixEpoch, "sun.zip"),
            new(GameSystem.GameBoy, "Blue", "DMG-APBE", "USA", 1, "blue.gb", "d", DateTimeOffset.UnixEpoch, "blue.zip"),
        };
        VersionedJson.Write(P("library.json"), entries);
        var bad = Gen1Bytes();
        bad[0x2800] ^= 0x01;
        Put("red.sav", bad);
        Put("gold.sav", Gen2Bytes());
        using (var z = ZipFile.Open(P("sun.3dsave"), ZipArchiveMode.Create))
        {
            using var s = z.CreateEntry("Nintendo 3DS/0/0/title/00040000/00164800/data/00000001/main").Open();
            s.Write([9]);
        }

        var reports = SaveHealth.Scan(_root, EitherGen);

        Assert.Equal(3, reports.Count);
        Assert.Equal(SaveHealthState.ChecksumBad, reports.Single(r => r.Path == P("red.sav")).State);
        Assert.Equal(SaveHealthState.Ok, reports.Single(r => r.Path == P("gold.sav")).State);
        Assert.Equal(SaveHealthState.Ok, reports.Single(r => r.Path == P("sun.3dsave")).State);
    }

    [Fact]
    public void Gen5SaveChecksumProblemIsFoundAndRepaired()
    {
        var sav = new SAV5BW();
        var bytes = sav.Write(BinaryExportSetting.None).ToArray();
        Assert.Equal(SaveHealthState.Ok, SaveHealth.Check(Put("bw.sav", bytes)).State);

        bytes[0x100] ^= 0x77; // inside the first block
        var path = Put("bw-bad.sav", bytes);
        var report = SaveHealth.Check(path);
        Assert.Equal(SaveHealthState.ChecksumBad, report.State);
        Assert.True(report.CanRepair);

        var result = SaveHealth.Repair(path, new SaveHistory(P("bw.history")));
        Assert.True(result.Ok, result.Message);
        Assert.Equal(SaveHealthState.Ok, SaveHealth.Check(path).State);
    }

    [Fact]
    public void BadGen5ChecksumTellsThePlayerTheGameKeepsTwoCopiesButGen1And2DoNot()
    {
        var bw = new SAV5BW().Write(BinaryExportSetting.None).ToArray();
        bw[0x100] ^= 0x77;
        var gen5 = SaveHealth.Check(Put("bw-two.sav", bw));
        Assert.Equal(SaveHealthState.ChecksumBad, gen5.State);
        Assert.Contains(SaveHealth.TwoCopiesNote, gen5.Line, StringComparison.Ordinal);
        Assert.Contains("Restore this backup", gen5.Line, StringComparison.Ordinal);

        var red = Gen1Bytes();
        red[0x2800] ^= 0x5A;
        var gen1 = SaveHealth.Check(Put("red-one.sav", red), L1);
        Assert.Equal(SaveHealthState.ChecksumBad, gen1.State);
        Assert.DoesNotContain(SaveHealth.TwoCopiesNote, gen1.Line, StringComparison.Ordinal);
    }

    // V1141-3 (reviewer S7). A parameterless Gen 3/4 save cannot Write(), and a zeroed image is not found by the default PKHeX
    // loader (no signatures), so the synthetic cases pin the loader; the real-save cases below use the default one.
    private static (byte[] Bytes, Func<byte[], SaveFile?> Load) Synthetic(string kind) => kind switch
    {
        "frlg" => (new SAV3FRLG(new byte[0x20000]) { OT = "FIRE", TID16 = 1234 }.Write(BinaryExportSetting.None).ToArray(), b => new SAV3FRLG(b)),
        "emerald" => (new SAV3E(new byte[0x20000]) { OT = "EMER", TID16 = 1234 }.Write(BinaryExportSetting.None).ToArray(), b => new SAV3E(b)),
        "platinum" => (new SAV4Pt(new byte[0x80000]).Write(BinaryExportSetting.None).ToArray(), b => new SAV4Pt(b)),
        "hgss" => (new SAV4HGSS(new byte[0x80000]).Write(BinaryExportSetting.None).ToArray(), b => new SAV4HGSS(b)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [Theory]
    [InlineData("frlg", 0x0100, 0xE100)]
    [InlineData("emerald", 0x0100, 0xE100)]
    [InlineData("platinum", 0x0100, 0x40100)]
    [InlineData("hgss", 0x0100, 0x40100)]
    public void Gen3And4SavesAreFoundBackedUpRepairedAndReadBack(string kind, int offsetA, int offsetB)
    {
        var (good, load) = Synthetic(kind);
        Assert.Equal(SaveHealthState.Ok, SaveHealth.Check(Put(kind + "-ok.sav", good), load).State);

        var bad = (byte[])good.Clone();
        bad[offsetA] ^= 0x77; // both copies of the save, so the live one is hit whichever it is
        bad[offsetB] ^= 0x77;
        var path = Put(kind + "-bad.sav", bad);
        var report = SaveHealth.Check(path, load);
        Assert.Equal(SaveHealthState.ChecksumBad, report.State);
        Assert.True(report.CanRepair);
        Assert.Contains(SaveHealth.TwoCopiesNote, report.Line, StringComparison.Ordinal);

        var before = Hash(path);
        var history = new SaveHistory(P(kind + ".history"));
        var result = SaveHealth.Repair(path, history, null, load);

        Assert.True(result.Ok, result.Message);
        Assert.NotNull(result.Backup);
        Assert.Equal(before, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(P(kind + ".history"), result.Backup!.FileName)))));
        Assert.Equal(bad.Length, new FileInfo(path).Length);
        Assert.Equal(SaveHealthState.Ok, SaveHealth.Check(path, load).State);
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? "";
    }

    /// <summary>The default loader (SaveUtil detection, no pinned loader) on a real Gen 4 save (no real Gen 3 save with data exists here). Skipped quietly where the
    /// owner's save is not on this machine (test-games/ is not in git).</summary>
    [Theory]
    [InlineData("fixtures/platinum-d1-4.sav", 0x0100, 0x40100)]
    public void RealGen4SaveGoesThroughTheDefaultLoader(string file, int offsetA, int offsetB)
    {
        var source = Path.Combine(RepoRoot(), "test-games", file.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(source))
        {
            return;
        }

        var good = File.ReadAllBytes(source);
        var healthy = SaveHealth.Check(Put("real-ok.sav", good));
        Assert.Equal(SaveHealthState.Ok, healthy.State);

        var bad = (byte[])good.Clone();
        bad[offsetA] ^= 0x77;
        bad[offsetB] ^= 0x77;
        var path = Put("real-bad.sav", bad);
        var report = SaveHealth.Check(path);
        Assert.Equal(SaveHealthState.ChecksumBad, report.State);
        Assert.True(report.CanRepair);

        var result = SaveHealth.Repair(path, new SaveHistory(P("real.history")));
        Assert.True(result.Ok, result.Message);
        Assert.NotNull(result.Backup);
        Assert.Equal(SaveHealthState.Ok, SaveHealth.Check(path).State);
    }
}
