using System.IO.Compression;
using PKHeX.Core;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public sealed class Gen4RibbonIconsTests
{
    private static byte[]? PlatinumRom()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        var folder = Path.Combine(dir ?? "", "test-games");
        if (!Directory.Exists(folder) || Directory.GetFiles(folder, "Pokemon - Platinum*.zip").FirstOrDefault() is not { } zip)
        {
            return null; // Ryan's own folder; absent on a clean checkout
        }

        using var archive = ZipFile.OpenRead(zip);
        using var ms = new MemoryStream();
        using (var s = archive.Entries.First(e => e.Name.EndsWith(".nds", StringComparison.OrdinalIgnoreCase)).Open())
        {
            s.CopyTo(ms);
        }

        return ms.ToArray();
    }

    [Fact]
    public void JunkIsNotAPlatinumRom()
    {
        Assert.Null(Gen4RibbonIcons.Load(new byte[0x4000]));
        Assert.Null(Gen4RibbonIcons.Load([]));
    }

    [Fact]
    public void KeysRoundTripAndUnknownRibbonsHaveNone()
    {
        Assert.Equal(0, Gen4RibbonIcons.Key("RibbonChampionKalos"));
        Assert.Null(Gen4RibbonIcons.FromKey(0));
        foreach (var name in Gen4RibbonIcons.Names)
        {
            Assert.Equal((name, 3), Gen4RibbonIcons.FromKey(Gen4RibbonIcons.Key(name, 3)));
        }
    }

    [Fact]
    public void EveryNamedRibbonIsARealPkhexRibbon()
    {
        var real = RibbonInfo.GetRibbonInfo(new PK4()).Concat(RibbonInfo.GetRibbonInfo(new PK3())).Select(i => i.Name).ToHashSet(StringComparer.Ordinal);
        var missing = Gen4RibbonIcons.Names.Where(n => !real.Contains(n)).ToList();
        Assert.True(missing.Count == 0, "not PKHeX Gen 4 ribbons: " + string.Join(", ", missing));
    }

    [Fact]
    public void PlatinumGivesEveryRibbonItsOwnPicture()
    {
        if (PlatinumRom() is not { } rom)
        {
            return;
        }

        var icons = Gen4RibbonIcons.Load(rom);
        Assert.NotNull(icons);
        Assert.Null(icons.Icon("RibbonChampionKalos"));
        Assert.Null(icons.Icon("RibbonCountG3Cool", 0));
        var seen = new HashSet<string>();
        foreach (var name in Gen4RibbonIcons.Names)
        {
            var rgba = icons.Icon(name, 2);
            Assert.NotNull(rgba);
            Assert.Equal(32 * 32 * 4, rgba.Length);
            Assert.Contains(Enumerable.Range(0, 32 * 32).Select(i => rgba[i * 4 + 3]), a => a > 0); // not blank
            seen.Add(Convert.ToHexString(rgba));
        }

        Assert.True(seen.Count >= 60, $"only {seen.Count} distinct pictures");
        // the five categories share one drawing and differ by palette row
        Assert.NotEqual(icons.Icon("RibbonG4Cool"), icons.Icon("RibbonG4Beauty"));
        Assert.NotEqual(icons.Icon("RibbonG4Cool"), icons.Icon("RibbonG4CoolGreat"));
        Assert.Equal(icons.Icon("RibbonCountG3Tough", 3), icons.Icon("RibbonCountG3Tough", 3));
    }

    [Fact]
    public void OtherDsGamesGiveNoRibbonPictures()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        var diamond = Directory.Exists(Path.Combine(dir ?? "", "test-games"))
            ? Directory.GetFiles(Path.Combine(dir!, "test-games"), "Pokemon - Diamond*.zip").FirstOrDefault() : null;
        if (diamond is null)
        {
            return;
        }

        using var archive = ZipFile.OpenRead(diamond);
        using var ms = new MemoryStream();
        using (var s = archive.Entries.First(e => e.Name.EndsWith(".nds", StringComparison.OrdinalIgnoreCase)).Open())
        {
            s.CopyTo(ms);
        }

        Assert.Null(Gen4RibbonIcons.Load(ms.ToArray()));
    }

    [Fact]
    public void LibraryCachesRibbonPicturesFromPlatinum()
    {
        if (PlatinumRom() is not { } rom)
        {
            return;
        }

        var root = Path.Combine(Path.GetTempPath(), "tg-ribbon-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, "plat.nds");
            File.WriteAllBytes(path, rom);
            var cache = Path.Combine(root, "cache");
            var lib = new SpriteLibrary(cache, [], [(path, "PLATINUM0123456789AB")]);
            var png = lib.RibbonPng("RibbonG4Cool");
            Assert.NotNull(png);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);
            Assert.Null(lib.RibbonPng("RibbonChampionKalos"));
            Assert.Equal(png, lib.Png(SpriteKind.Ribbon, Gen4RibbonIcons.Key("RibbonG4Cool", 1)));
            File.Delete(path);
            // the cache answers without the ROM
            Assert.Equal(png, new SpriteLibrary(cache, [], [(path, "PLATINUM0123456789AB")]).RibbonPng("RibbonG4Cool"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
