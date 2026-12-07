using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V115-8 (e): the perceptual-hash look-alike check for the cover grid.</summary>
public sealed class CoverLookAlikeTests
{
    private static PngReader.Image Picture(int w, int h, Func<int, int, byte> grey)
    {
        var rgba = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                rgba[i] = rgba[i + 1] = rgba[i + 2] = grey(x, y);
                rgba[i + 3] = 255;
            }
        }

        return new PngReader.Image(w, h, rgba);
    }

    [Fact]
    public void TheSamePictureAtAnotherSizeHasTheSameHash()
    {
        byte Ramp(int x, int y, int w) => (byte)(255 * x / w);
        var small = Picture(160, 144, (x, y) => Ramp(x, y, 160));
        var big = Picture(480, 432, (x, y) => Ramp(x, y, 480));
        Assert.True(CoverLookAlike.Distance(CoverLookAlike.Hash(small), CoverLookAlike.Hash(big)) <= 1);
    }

    [Fact]
    public void DifferentPicturesAreFarApart()
    {
        var ramp = Picture(160, 144, (x, _) => (byte)(255 * x / 160));
        var checker = Picture(160, 144, (x, y) => (byte)(((x / 18 + y / 18) % 2) * 255));
        Assert.True(CoverLookAlike.Distance(CoverLookAlike.Hash(ramp), CoverLookAlike.Hash(checker)) > CoverLookAlike.MaxDistance);
    }

    [Fact]
    public void FindListsOnlyThePairsWithinTheLimitClosestFirst()
    {
        var covers = new[]
        {
            new CoverLookAlike.Cover("Crystal", 0xFFFF_0000_FFFF_0000UL),
            new CoverLookAlike.Cover("Crystal (Rev 1)", 0xFFFF_0000_FFFF_0000UL),
            new CoverLookAlike.Cover("Crystal Legacy", 0xFFFF_0000_FFFF_0003UL),
            new CoverLookAlike.Cover("Silver", 0x0000_FFFF_0000_FFFFUL),
        };
        var pairs = CoverLookAlike.Find(covers);
        Assert.Equal(3, pairs.Count);
        Assert.Equal(0, pairs[0].Distance);
        Assert.All(pairs, p => Assert.DoesNotContain("Silver", p.A + p.B));
        Assert.StartsWith("COVERS 4 covers, 3 look-alike", CoverLookAlike.Report(pairs, 4)[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ScanSkipsGamesWithNoPictureAndReadsTheCachedOnes()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-lookalike-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Covers"));
        try
        {
            LibraryEntry Game(string title, string sha) =>
                new(GameSystem.GameBoyColor, title, "", "USA", 2, title + ".gbc", sha, DateTimeOffset.UnixEpoch, title + ".gbc");
            var rgb = new byte[160 * 144 * 3];
            for (var i = 0; i < rgb.Length; i += 3)
            {
                rgb[i] = rgb[i + 1] = rgb[i + 2] = (byte)((i / 3 % 160) * 255 / 160);
            }

            var png = PngWriter.Write(rgb, 160, 144);
            var a = Game("A", "AA");
            var b = Game("B", "BB");
            File.WriteAllBytes(TitlePictureCache.PathFor(root, a), png);
            File.WriteAllBytes(TitlePictureCache.PathFor(root, b), png);
            var pairs = CoverLookAlike.Scan(root, [a, b, Game("C", "CC")]);
            var pair = Assert.Single(pairs);
            Assert.Equal(0, pair.Distance);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Runs the check over the audit library (artifacts/v115/9-lib, the 37 pictures the real Player made) and writes
    /// test-results/covers.txt; skipped where that folder does not exist. It reports, it does not fail on look-alikes: V115-8's
    /// later parts are what clears them, and the file shows how many are left.</summary>
    [Fact]
    public void AuditLibraryReportIsWrittenToTestResults()
    {
        var repo = AppContext.BaseDirectory;
        while (repo is not null && !File.Exists(Path.Combine(repo, "Tallgrass.sln")))
        {
            repo = Path.GetDirectoryName(repo);
        }

        if (repo is null)
        {
            return;
        }

        var lib = Path.Combine(repo, "artifacts", "v115", "9-lib");
        if (!File.Exists(Path.Combine(lib, "library.json")))
        {
            return;
        }

        var entries = new LibraryImporter(lib).ReadManifest();
        var pairs = CoverLookAlike.Scan(lib, entries);
        var covers = entries.Count(e => TitlePictureCache.Exists(lib, e));
        var results = Path.Combine(repo, "test-results");
        Directory.CreateDirectory(results);
        File.WriteAllLines(Path.Combine(results, "covers.txt"), CoverLookAlike.Report(pairs, covers));
        Assert.True(covers > 0);
    }
}

/// <summary>Task V115-8 (b, c): the label that tells twin tiles apart.</summary>
public sealed class VariantLabelTests
{
    private static LibraryEntry Game(string title, string sha, string file, bool hack = false, string region = "USA") =>
        new(GameSystem.GameBoyColor, title, "", region, 2, file, sha, DateTimeOffset.UnixEpoch, file, hack);

    [Fact]
    public void TwinDumpsAreToldApartAndASingleGameHasNoLabel()
    {
        var a = Game("Pokémon Crystal Version", "A1", "Crystal (USA).zip");
        var b = Game("Pokémon Crystal Version (Rev 1)", "B2", "Crystal (USA, Europe) (Rev 1).zip");
        var legacy = Game("Pokémon Crystal Legacy 1.3.1", "C3", "Legacy.gbc", hack: true);
        var gold = Game("Pokémon Gold Version", "D4", "Gold.zip");
        IReadOnlyList<LibraryEntry> all = [a, b, legacy, gold];
        Assert.Equal("Original", LibraryCards.VariantLabel(a, all));
        Assert.Equal("Rev 1", LibraryCards.VariantLabel(b, all));
        Assert.Equal("Hack", LibraryCards.VariantLabel(legacy, all));
        Assert.Equal("", LibraryCards.VariantLabel(gold, all));
    }

    [Fact]
    public void AHackOrUnknownTitleTakesTheSampledAccentWhenOneExists()
    {
        var hack = Game("Pokémon Odyssey", "E5", "Odyssey.gbc", hack: true);
        var crystal = Game("Pokémon Crystal Version", "A1", "Crystal.zip");
        var cards = LibraryCards.Build([hack, crystal], TvConsole.All, LibrarySort.Title, DateTimeOffset.UnixEpoch, _ => null,
            sampledAccent: e => e == hack ? "#AA3366" : "#000000");
        Assert.Equal("#AA3366", cards.Single(c => c.Entry == hack).Accent);
        Assert.Equal(GameAccent.For(crystal.Title), cards.Single(c => c.Entry == crystal).Accent);
        var plain = LibraryCards.Build([hack], TvConsole.All, LibrarySort.Title, DateTimeOffset.UnixEpoch, _ => null);
        Assert.Equal(GameAccent.Default, plain[0].Accent);
    }
}
