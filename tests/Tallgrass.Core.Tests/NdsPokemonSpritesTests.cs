using System.IO.Compression;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V200-19 H1 (review P1-3, look rule 11): Gen 4 front pictures read from the player's own DS ROM. The real-ROM tests need
/// Ryan's dumps in test-games and pass without checking anything when they are absent (a clean checkout has none).</summary>
public sealed class NdsPokemonSpritesTests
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

    /// <summary>The game's own cipher: the key sits in the (transparent, zero) corner word, each word XOR-ed with the LCG's low 16 bits.</summary>
    private static byte[] Encrypt(byte[] plain, ushort key, bool fromEnd)
    {
        var data = (byte[])plain.Clone();
        var words = data.Length / 2;
        uint seed = key;
        for (var n = 0; n < words; n++)
        {
            var i = fromEnd ? words - 1 - n : n;
            var word = (ushort)((data[i * 2] | data[i * 2 + 1] << 8) ^ (ushort)seed);
            data[i * 2] = (byte)word;
            data[i * 2 + 1] = (byte)(word >> 8);
            seed = seed * 0x41C64E6D + 0x6073;
        }

        return data;
    }

    private static byte[] Drawing(int seed)
    {
        // a 160x80 sheet: transparent edges, a block of colours in the middle of each frame
        var plain = new byte[6400];
        var random = new Random(seed);
        for (var y = 20; y < 60; y++)
        {
            for (var x = 10; x < 70; x++)
            {
                plain[y * 80 + x] = (byte)random.Next(1, 256);
            }
        }

        return plain;
    }

    [Theory]
    [InlineData(false)] // Platinum, HeartGold, SoulSilver: key in the first word
    [InlineData(true)] // Diamond, Pearl: key in the last word
    public void DecryptFindsTheDirectionAndUndoesTheStream(bool fromEnd)
    {
        var plain = Drawing(fromEnd ? 2 : 1);
        var cipher = Encrypt(plain, 0xBEEF, fromEnd);
        Assert.NotEqual(plain, cipher);
        Assert.Equal(plain, NdsPokemonSprites.Decrypt(cipher));
    }

    [Fact]
    public void CutKeepsSmallDrawingsAt64AndBigOnesAt80()
    {
        static byte[] Frame(int x0, int y0, int x1, int y1)
        {
            var rgba = new byte[80 * 80 * 4];
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    rgba[(y * 80 + x) * 4] = (byte)x;
                    rgba[(y * 80 + x) * 4 + 3] = 255;
                }
            }

            return rgba;
        }

        var (small, side) = NdsPokemonSprites.Cut(Frame(20, 30, 59, 79)); // 40 x 50, standing on the frame's floor
        Assert.Equal(64, side);
        Assert.Equal(40 * 50, Enumerable.Range(0, 64 * 64).Count(i => small[i * 4 + 3] != 0)); // nothing lost
        var (big, bigSide) = NdsPokemonSprites.Cut(Frame(2, 5, 77, 79)); // 76 wide: does not fit
        Assert.Equal(80, bigSide);
        Assert.Equal(80 * 80 * 4, big.Length);
        Assert.Equal(80, NdsPokemonSprites.Cut(new byte[80 * 80 * 4]).Size); // empty: left as is
    }

    [Fact]
    public void JunkIsNotARom()
    {
        Assert.Null(NdsPokemonSprites.Load([]));
        Assert.Null(NdsPokemonSprites.Load(new byte[0x4000]));
    }

    [Theory]
    [InlineData("Pokemon - Platinum")]
    [InlineData("Pokemon - Diamond")]
    [InlineData("Pokemon - Pearl")]
    [InlineData("Pokemon - HeartGold")]
    [InlineData("Pokemon - SoulSilver")]
    public void EveryGen4SpeciesDecodesFromTheOwnersRom(string prefix)
    {
        if (RomFromZip(prefix) is not { } rom)
        {
            return;
        }

        var sprites = NdsPokemonSprites.Load(rom);
        Assert.NotNull(sprites);
        Assert.Null(sprites.Front(0));
        Assert.Null(sprites.Front(494));
        for (var species = 1; species <= NdsPokemonSprites.LastSpecies; species++)
        {
            var (rgba, size) = sprites.Front(species) ?? throw new Xunit.Sdk.XunitException($"{prefix}: no front for {species}");
            Assert.True(size is 64 or 80, $"{prefix} {species}: side {size}");
            var opaque = Enumerable.Range(0, size * size).Count(i => rgba[i * 4 + 3] != 0);
            // a wrong key gives noise over the whole frame; a right one leaves the drawing on a transparent ground
            Assert.InRange(opaque, size * size / 50, size * size * 3 / 4);
            Assert.True(rgba[3] == 0 && rgba[^1] == 0, $"{prefix} {species}: a corner is not transparent");
        }

        var turtwig = sprites.Front(387)!.Value;
        var shiny = sprites.Front(387, shiny: true)!.Value;
        Assert.Equal(64, turtwig.Size); // a small drawing is cut to the Gen 3 size
        Assert.Equal(turtwig.Rgba.Where((_, i) => i % 4 == 3), shiny.Rgba.Where((_, i) => i % 4 == 3)); // same shape...
        Assert.NotEqual(turtwig.Rgba, shiny.Rgba); // ...other colours
        Assert.Equal(80, sprites.Front(487)!.Value.Size); // Giratina fills the frame
    }

    [Fact]
    public void AGen5RomIsNotAGen4Source()
    {
        if (RomFromZip("Pokemon - Black Version (") is not { } rom)
        {
            return;
        }

        Assert.Null(NdsPokemonSprites.Load(rom)); // its a/0/0/4 is a packed Gen 5 archive
    }

    [Fact]
    public void LibraryServesGen4FrontsFromADsGameAndCachesThem()
    {
        if (Zip("Pokemon - Platinum") is not { } zip)
        {
            return;
        }

        var root = Path.Combine(Path.GetTempPath(), "tg-sprites-ds-" + Guid.NewGuid().ToString("N"));
        try
        {
            var lib = new SpriteLibrary(Path.Combine(root, "cache"), [], [(zip, "0123456789ABCDEF0000")]);
            Assert.True(lib.HasDsCandidates);
            Assert.False(lib.HasCandidates);
            var png = lib.Png(SpriteKind.Front, 387);
            Assert.NotNull(png);
            Assert.Equal(0x89, png[0]);
            var cached = Path.Combine(root, "cache", "0123456789ABCDEF", "ds-front-387.png");
            Assert.True(File.Exists(cached));
            Assert.Equal(png, File.ReadAllBytes(cached));
            Assert.NotNull(lib.Png(SpriteKind.FrontShiny, 396));
            Assert.True(File.Exists(Path.Combine(root, "cache", "0123456789ABCDEF", "ds-shiny-396.png")));

            Assert.Null(lib.Png(SpriteKind.Front, 25)); // 1-386 stay with a Gen 3 game
            Assert.Null(lib.Png(SpriteKind.Front, 494)); // Gen 5: not read
            Assert.Null(lib.Png(SpriteKind.Icon, 387)); // box icons: not read from a DS game

            // a second library over the same cache reads the PNG, not the ROM (the ROM path is gone)
            var again = new SpriteLibrary(Path.Combine(root, "cache"), [], [(Path.Combine(root, "missing.zip"), "0123456789ABCDEF0000")]);
            Assert.Equal(png, again.Png(SpriteKind.Front, 387));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}
