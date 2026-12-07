using System.IO.Compression;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public sealed class SpriteLibraryTests
{
    [Fact]
    public void NoRomMeansNoPicture()
    {
        var lib = new SpriteLibrary(Path.Combine(Path.GetTempPath(), "tg-sprites-none-" + Guid.NewGuid().ToString("N")), []);
        Assert.False(lib.HasCandidates);
        Assert.Null(lib.Png(SpriteKind.Front, 25));
    }

    [Fact]
    public void UnreadableOrNonGen3RomsAreSkipped()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-sprites-bad-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var junk = Path.Combine(root, "junk.gba");
            File.WriteAllBytes(junk, new byte[0x200000]);
            var lib = new SpriteLibrary(Path.Combine(root, "cache"), [(Path.Combine(root, "missing.gba"), "AAAAAAAAAAAAAAAA"), (junk, "BBBBBBBBBBBBBBBB")]);
            Assert.Null(lib.Png(SpriteKind.Icon, 1));
            Assert.False(Directory.Exists(Path.Combine(root, "cache")));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void OutOfRangeSpeciesGiveNothing()
    {
        var lib = new SpriteLibrary(Path.GetTempPath(), []);
        Assert.Null(lib.Png(SpriteKind.Front, 0));
        Assert.Null(lib.Png(SpriteKind.Front, 387));
    }

    [Fact]
    public void ForLibraryPutsOfficialDumpsBeforeHacksAndSkipsOtherSystems()
    {
        LibraryEntry Make(GameSystem s, int gen, string file, bool hack) =>
            new(s, file, "AXVE", "USA", gen, file, "0123456789ABCDEF0123", DateTimeOffset.UnixEpoch, file, hack);
        var lib = SpriteLibrary.ForLibrary("root",
            [Make(GameSystem.GameBoyAdvance, 3, "hack.gba", true), Make(GameSystem.NintendoDS, 4, "ds.nds", false), Make(GameSystem.GameBoyAdvance, 3, "ruby.gba", false)],
            "cache");
        Assert.True(lib.HasCandidates);

        // V146-1c: a Gen 5 DS game is a ball source (Dream Ball); a 3DS game is not
        Assert.True(SpriteLibrary.ForLibrary("root", [Make(GameSystem.NintendoDS, 5, "black.nds", false)], "cache").HasBallCandidates);
        Assert.False(SpriteLibrary.ForLibrary("root", [Make(GameSystem.Nintendo3DS, 6, "x.3ds", false)], "cache").HasBallCandidates);
    }

    [Fact]
    public void BallIconsSkipAGameWithoutItemIconsAndAreCached()
    {
        var lib0 = new SpriteLibrary(Path.GetTempPath(), []);
        Assert.Null(lib0.BallPng(4));
        Assert.Null(lib0.BallPng(0));

        var folder = Path.Combine(RepoRoot(), "test-games");
        string? Zip(string prefix) => Directory.Exists(folder) ? Directory.GetFiles(folder, prefix + "*.zip").FirstOrDefault() : null;
        if (Zip("Pokemon - Ruby") is not { } ruby || Zip("Pokemon - FireRed") is not { } fireRed)
        {
            return; // Ryan's own folder; absent on a clean checkout
        }

        var cache = Path.Combine(Path.GetTempPath(), "tg-sprites-balls-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Ruby is the picture source (first in order) but has no item icons, so the balls come from FireRed
            var lib = new SpriteLibrary(cache, [(ruby, "RUBY0123456789ABCDEF"), (fireRed, "FIRERED0123456789ABC")]);
            Assert.NotNull(lib.Png(SpriteKind.Icon, 25));
            var poke = lib.BallPng(4);
            Assert.NotNull(poke);
            Assert.Null(lib.BallPng(13)); // Dusk Ball is not in a Gen 3 game
            Assert.True(File.Exists(Path.Combine(cache, "FIRERED012345678", "ball-4.png")));
            Assert.Equal(poke, new SpriteLibrary(cache, [(ruby, "RUBY0123456789ABCDEF"), (fireRed, "FIRERED0123456789ABC")]).BallPng(4));
        }
        finally
        {
            Directory.Delete(cache, true);
        }
    }

    [Fact]
    public void RealRomIsDecodedOnceThenServedFromTheCache()
    {
        var folder = Path.Combine(RepoRoot(), "test-games");
        var zip = Directory.Exists(folder) ? Directory.GetFiles(folder, "Pokemon - Emerald*.zip").FirstOrDefault() : null;
        if (zip is null)
        {
            return; // Ryan's own folder; absent on a clean checkout
        }

        var root = Path.Combine(Path.GetTempPath(), "tg-sprites-real-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var rom = Path.Combine(root, "emerald.gba");
            using (var archive = ZipFile.OpenRead(zip))
            {
                archive.Entries.First(e => e.Name.EndsWith(".gba", StringComparison.OrdinalIgnoreCase)).ExtractToFile(rom);
            }

            var cache = Path.Combine(root, "cache");
            var lib = new SpriteLibrary(cache, [(rom, "EMERALD0123456789ABCDEF")]);
            var first = lib.Png(SpriteKind.Front, 25);
            Assert.NotNull(first);
            Assert.Equal(0x89, first![0]);
            Assert.NotNull(lib.Png(SpriteKind.Icon, 25));
            Assert.NotNull(lib.Png(SpriteKind.FrontShiny, 25));
            Assert.NotNull(lib.Png(SpriteKind.Silhouette, 25));
            var dir = Path.Combine(cache, "EMERALD012345678");
            Assert.True(File.Exists(Path.Combine(dir, "front-25.png")));
            Assert.True(File.Exists(Path.Combine(dir, "icon-25.png")));
            Assert.False(File.Exists(Path.Combine(dir, "silhouette-25.png")));

            File.Delete(rom); // the cached picture is served without the ROM being read again
            var again = new SpriteLibrary(cache, [(rom, "EMERALD0123456789ABCDEF")]);
            Assert.Equal(first, again.Png(SpriteKind.Front, 25));
            Assert.Null(again.Png(SpriteKind.Front, 26)); // not cached and no ROM to decode it from
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void BrokenZipIsSkipped()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-sprites-badzip-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var bad = Path.Combine(root, "bad.zip");
            File.WriteAllBytes(bad, [1, 2, 3, 4]);
            var lib = new SpriteLibrary(Path.Combine(root, "cache"), [(bad, "CCCCCCCCCCCCCCCC")]);
            Assert.Null(lib.Png(SpriteKind.Icon, 1));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void ZippedRomIsReadInPlace()
    {
        var folder = Path.Combine(RepoRoot(), "test-games");
        var zip = Directory.Exists(folder) ? Directory.GetFiles(folder, "Pokemon - Emerald*.zip").FirstOrDefault() : null;
        if (zip is null)
        {
            return; // Ryan's own folder; absent on a clean checkout
        }

        var cache = Path.Combine(Path.GetTempPath(), "tg-sprites-zip-" + Guid.NewGuid().ToString("N"));
        try
        {
            var lib = new SpriteLibrary(cache, [(zip, "ZIPEMERALD0123456789")]);
            Assert.NotNull(lib.Png(SpriteKind.Icon, 25));
        }
        finally
        {
            if (Directory.Exists(cache))
            {
                Directory.Delete(cache, true);
            }
        }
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
}
