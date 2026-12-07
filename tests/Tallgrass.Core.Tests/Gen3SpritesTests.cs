using System.IO.Compression;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public sealed class Gen3SpritesTests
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

    private static byte[]? RomFromZip(string startsWith)
    {
        var folder = Path.Combine(Repo(), "test-games");
        if (!Directory.Exists(folder))
        {
            return null; // Ryan's own folder; absent on a clean checkout
        }

        var zip = Directory.GetFiles(folder, startsWith + "*.zip").FirstOrDefault();
        if (zip is null)
        {
            return null;
        }

        using var archive = ZipFile.OpenRead(zip);
        var entry = archive.Entries.First(e => e.Name.EndsWith(".gba", StringComparison.OrdinalIgnoreCase));
        using var ms = new MemoryStream();
        using (var s = entry.Open())
        {
            s.CopyTo(ms);
        }

        return ms.ToArray();
    }

    [Fact]
    public void Lz77DecodesLiteralsAndBackReferences()
    {
        // 10 08 00 00 | flags 0b0010_0000: 2 literals, then a copy of length 3 from distance 2, ...
        byte[] data = [0x10, 0x05, 0x00, 0x00, 0x20, 0xAA, 0xBB, 0x00, 0x01];
        var result = Gen3Sprites.Lz77(data, 0, 16);
        Assert.NotNull(result);
        Assert.Equal([0xAA, 0xBB, 0xAA, 0xBB, 0xAA], result);
        Assert.Null(Gen3Sprites.Lz77(data, 0, 4));
        Assert.Null(Gen3Sprites.Lz77([0x11, 1, 0, 0, 0], 0, 16));
    }

    [Theory]
    [InlineData("Pokemon - Emerald")]
    [InlineData("Pokemon - FireRed")]
    [InlineData("Pokemon - LeafGreen")]
    [InlineData("Pokemon - Ruby")]
    [InlineData("Pokemon - Sapphire")]
    public void SpikeDumpsASheetPerGame(string prefix)
    {
        if (RomFromZip(prefix) is not { } rom)
        {
            return;
        }

        var sprites = Gen3Sprites.Load(rom);
        Assert.NotNull(sprites);
        Assert.True(sprites!.HasIcons);
        foreach (var n in new[] { 1, 25, 151, 252, 384 })
        {
            Assert.True(sprites.Front(n)!.Any(b => b != 0), $"front {n}");
            Assert.True(sprites.Icon(n)!.Any(b => b != 0), $"icon {n}");
        }

        var species = new[] { 1, 4, 7, 25, 150, 151, 252, 255, 258, 384 };
        const int cell = 64;
        var width = cell * species.Length;
        var sheet = new byte[width * cell * 2 * 4];
        for (var i = 0; i < species.Length; i++)
        {
            Blit(sheet, width, i * cell, 0, sprites.Front(species[i]), cell);
            Blit(sheet, width, i * cell, 64, sprites.Icon(species[i]), 32);
            Blit(sheet, width, i * cell + 32, 64, sprites.Front(species[i], shiny: true) is { } s ? Half(s) : null, 32);
        }

        var dir = Path.Combine(Repo(), "test-results", "sprites");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, prefix.Replace("Pokemon - ", "").ToLowerInvariant() + ".png"), Gen3Sprites.ToPng(sheet, width, cell * 2));
    }

    [Theory]
    [InlineData("Pokemon - Emerald", true)]
    [InlineData("Pokemon - FireRed", true)]
    [InlineData("Pokemon - LeafGreen", true)]
    [InlineData("Pokemon - Ruby", false)]
    public void BallIconsComeFromTheItemTable(string prefix, bool hasItems)
    {
        if (RomFromZip(prefix) is not { } rom)
        {
            return;
        }

        var sprites = Gen3Sprites.Load(rom)!;
        Assert.Equal(hasItems, sprites.HasItemIcons);
        if (!hasItems)
        {
            Assert.Null(sprites.ItemIcon(4));
            return;
        }

        const int cell = Gen3Sprites.ItemIconSize;
        var sheet = new byte[cell * 13 * cell * 4];
        for (var ball = 1; ball <= 12; ball++)
        {
            var icon = sprites.ItemIcon(ball);
            Assert.True(icon!.Any(b => b != 0), $"ball {ball}");
            Blit(sheet, cell * 13, ball * cell, 0, icon, cell);
        }

        // Poke Ball (4): its top half is mostly red, the bottom mostly white
        var poke = sprites.ItemIcon(4)!;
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
        File.WriteAllBytes(Path.Combine(dir, "balls-" + prefix.Replace("Pokemon - ", "").ToLowerInvariant() + ".png"), Gen3Sprites.ToPng(sheet, cell * 13, cell));
        Assert.True(red > 20 && white > 20, $"red {red}, white {white}"); // 29 and 27 in Emerald, FireRed and LeafGreen
    }

    private static byte[] Half(byte[] rgba64)
    {
        var o = new byte[32 * 32 * 4];
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                Array.Copy(rgba64, ((y * 2) * 64 + x * 2) * 4, o, (y * 32 + x) * 4, 4);
            }
        }

        return o;
    }

    private static void Blit(byte[] sheet, int sheetWidth, int x0, int y0, byte[]? rgba, int size)
    {
        if (rgba is null)
        {
            return;
        }

        for (var y = 0; y < size; y++)
        {
            Array.Copy(rgba, y * size * 4, sheet, ((y0 + y) * sheetWidth + x0) * 4, size * 4);
        }
    }
}

