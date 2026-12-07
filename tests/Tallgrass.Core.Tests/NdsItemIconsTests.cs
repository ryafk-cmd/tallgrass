using System.IO.Compression;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public sealed class NdsItemIconsTests
{
    private static string Repo()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? "";
    }

    private static string? Zip(string startsWith)
    {
        var folder = Path.Combine(Repo(), "test-games");
        return Directory.Exists(folder) ? Directory.GetFiles(folder, startsWith + "*.zip").FirstOrDefault() : null;
    }

    private static byte[]? RomFromZip(string startsWith)
    {
        if (Zip(startsWith) is not { } zip)
        {
            return null; // Ryan's own folder; absent on a clean checkout
        }

        using var archive = ZipFile.OpenRead(zip);
        var entry = archive.Entries.First(e => e.Name.EndsWith(".nds", StringComparison.OrdinalIgnoreCase));
        using var ms = new MemoryStream();
        using (var s = entry.Open())
        {
            s.CopyTo(ms);
        }

        return ms.ToArray();
    }

    [Fact]
    public void BallItemMapsPkhexBallsToGen4Items()
    {
        Assert.Null(NdsItemIcons.BallItem(0));
        Assert.Equal(1, NdsItemIcons.BallItem(1));
        Assert.Equal(13, NdsItemIcons.BallItem(13));
        Assert.Equal(16, NdsItemIcons.BallItem(16));
        Assert.Equal(492, NdsItemIcons.BallItem(17)); // Fast Ball
        Assert.Equal(499, NdsItemIcons.BallItem(24)); // Sport Ball
        Assert.Equal(576, NdsItemIcons.BallItem(25)); // Dream Ball, Gen 5
        Assert.Null(NdsItemIcons.BallItem(26)); // Beast Ball, Gen 7
    }

    [Fact]
    public void JunkIsNotARom()
    {
        Assert.Null(NdsItemIcons.Load(new byte[0x4000]));
        Assert.Null(NdsItemIcons.Load([]));
        Assert.Null(NdsItemIcons.Unpack(new byte[64]));
        Assert.Null(NdsItemIcons.Unpack([1, 2, 3]));
    }

    [Theory]
    [InlineData("Pokemon - Diamond", 465, false)]
    [InlineData("Pokemon - Platinum", 468, false)]
    [InlineData("Pokemon - HeartGold", 537, true)]
    public void BallIconsComeFromTheDsItemTable(string prefix, int items, bool apricorns)
    {
        if (RomFromZip(prefix) is not { } rom)
        {
            return;
        }

        var icons = NdsItemIcons.Load(rom);
        Assert.NotNull(icons);
        Assert.Equal(items, icons.ItemCount);
        Assert.Null(icons.Icon(0));
        Assert.Null(icons.Icon(items));

        const int cell = NdsItemIcons.IconSize;
        var sheet = new byte[cell * 25 * cell * 4];
        for (var ball = 1; ball <= 24; ball++)
        {
            var icon = icons.Icon(NdsItemIcons.BallItem(ball)!.Value);
            if (ball > 16 && !apricorns)
            {
                Assert.Null(icon);
                continue;
            }

            Assert.NotNull(icon);
            Assert.Equal(cell * cell * 4, icon.Length);
            Assert.True(icon.Where((_, i) => i % 4 == 3).Count(a => a != 0) > 60, $"ball {ball}");
            Blit(sheet, cell * 25, ball * cell, icon);
        }

        // Poke Ball (4): red top, white bottom
        var poke = icons.Icon(4)!;
        int red = 0, white = 0;
        for (var i = 0; i < poke.Length; i += 4)
        {
            if (poke[i + 3] != 0 && poke[i] > 180 && poke[i + 1] < 100)
            {
                red++;
            }
            else if (poke[i + 3] != 0 && poke[i] > 200 && poke[i + 1] > 200 && poke[i + 2] > 200)
            {
                white++;
            }
        }

        var dir = Path.Combine(Repo(), "test-results", "sprites");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "balls-" + prefix.Replace("Pokemon - ", "").ToLowerInvariant() + ".png"), Gen3Sprites.ToPng(sheet, cell * 25, cell));
        Assert.True(red > 20 && white > 20, $"red {red}, white {white}");
    }

    [Theory]
    [InlineData("Pokemon - Black Version (", 627)]
    [InlineData("Pokemon - White Version 2", 639)]
    public void Gen5GivesTheDreamBallAndTheOlderBalls(string prefix, int items)
    {
        if (RomFromZip(prefix) is not { } rom)
        {
            return;
        }

        var icons = NdsItemIcons.Load(rom);
        Assert.NotNull(icons);
        Assert.Equal(items, icons.ItemCount);
        Assert.Null(icons.Icon(0));

        const int cell = NdsItemIcons.IconSize;
        var sheet = new byte[cell * 26 * cell * 4];
        foreach (var ball in Enumerable.Range(1, 16).Append(25))
        {
            var icon = icons.Icon(NdsItemIcons.BallItem(ball)!.Value);
            Assert.NotNull(icon);
            Assert.True(icon.Where((_, i) => i % 4 == 3).Count(a => a != 0) > 60, $"ball {ball}");
            Blit(sheet, cell * 26, ball * cell, icon);
        }

        var dir = Path.Combine(Repo(), "test-results", "sprites");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "balls-gen5-" + items + ".png"), Gen3Sprites.ToPng(sheet, cell * 26, cell));

        // Dream Ball: a pink-purple ball, unlike the Poke Ball's red
        var dream = icons.Icon(NdsItemIcons.DreamBallItem)!;
        var pink = 0;
        for (var i = 0; i < dream.Length; i += 4)
        {
            if (dream[i + 3] != 0 && dream[i] > 180 && dream[i + 2] > 120 && dream[i + 1] < dream[i])
            {
                pink++;
            }
        }

        Assert.NotEqual(icons.Icon(4), dream);
        Assert.True(pink > 20, $"pink {pink}");
    }

    [Fact]
    public void LibraryTakesDsBallsFirstAndApricornsOnlyFromHeartGold()
    {
        if (Zip("Pokemon - FireRed") is not { } fireRed || Zip("Pokemon - HeartGold") is not { } heartGold ||
            Zip("Pokemon - Diamond") is not { } diamond)
        {
            return;
        }

        var cache = Path.Combine(Path.GetTempPath(), "tg-sprites-ds-" + Guid.NewGuid().ToString("N"));
        try
        {
            var lib = new SpriteLibrary(cache, [(fireRed, "FIRERED0123456789ABC")], [(heartGold, "HEARTGOLD0123456789A")]);
            Assert.True(lib.HasBallCandidates);
            var dusk = lib.BallPng(13);
            Assert.NotNull(dusk);
            Assert.NotNull(lib.BallPng(17));
            Assert.Null(lib.BallPng(25));
            Assert.True(File.Exists(Path.Combine(cache, "HEARTGOLD0123456", "ball-13.png")));
            Assert.NotNull(lib.BallPng(4)); // the DS game wins over FireRed, so every ball has the same art
            Assert.True(File.Exists(Path.Combine(cache, "HEARTGOLD0123456", "ball-4.png")));
            Assert.False(File.Exists(Path.Combine(cache, "FIRERED012345678", "ball-4.png")));
            Assert.Equal(dusk, new SpriteLibrary(cache, [], [(heartGold, "HEARTGOLD0123456789A")]).BallPng(13));

            var diamondOnly = new SpriteLibrary(Path.Combine(cache, "d"), [], [(diamond, "DIAMOND0123456789ABC")]);
            Assert.False(diamondOnly.HasCandidates);
            Assert.True(diamondOnly.HasBallCandidates);
            Assert.NotNull(diamondOnly.BallPng(16)); // Cherish Ball
            Assert.Null(diamondOnly.BallPng(17)); // no Apricorn balls in Diamond

            // V146-1c: a Gen 5 game after the Gen 4 one still serves the Dream Ball, which HeartGold has no icon for
            if (Zip("Pokemon - Black Version (") is { } black)
            {
                var withBlack = new SpriteLibrary(Path.Combine(cache, "b"), [], [(heartGold, "HEARTGOLD0123456789A"), (black, "BLACK0123456789ABCDE")]);
                Assert.NotNull(withBlack.BallPng(25));
                Assert.True(File.Exists(Path.Combine(cache, "b", "BLACK0123456789A", "ball-25.png")));
                Assert.Null(withBlack.BallPng(26)); // Beast Ball: 3DS only
            }
        }
        finally
        {
            Directory.Delete(cache, true);
        }
    }

    private static void Blit(byte[] sheet, int sheetWidth, int x0, byte[] rgba)
    {
        const int size = NdsItemIcons.IconSize;
        for (var y = 0; y < size; y++)
        {
            Array.Copy(rgba, y * size * 4, sheet, (y * sheetWidth + x0) * 4, size * 4);
        }
    }
}
