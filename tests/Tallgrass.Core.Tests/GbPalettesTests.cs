using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V1201-3: the six Game Boy palettes, the resolver, the stored settings and the pure frame remap.</summary>
public class GbPalettesTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-palettes-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static int Luma(uint rgb) => ((int)((rgb >> 16) & 0xFF) * 299 + (int)((rgb >> 8) & 0xFF) * 587 + (int)(rgb & 0xFF) * 114) / 1000;

    [Fact]
    public void SixPalettesEachHaveFourDistinctColoursOrderedLightToDark()
    {
        Assert.Equal(6, GbPalettes.All.Count);
        foreach (var p in GbPalettes.All)
        {
            Assert.Equal(4, p.Colours.Distinct().Count());
            Assert.True(Luma(p.Lightest) > Luma(p.Light) && Luma(p.Light) > Luma(p.Dark) && Luma(p.Dark) > Luma(p.Darkest), p.Name);
        }

        Assert.Equal(6, GbPalettes.All.Select(p => p.Name).Distinct().Count());
        Assert.Null(GbPalettes.Find(null));
        Assert.Null(GbPalettes.Find("None"));
        Assert.Null(GbPalettes.Find("Nope"));
        Assert.Equal("Tide", GbPalettes.Find("tide")!.Name);
    }

    [Fact]
    public void ResolverGameWinsNullFallsBackAndPrefsAreUnchanged()
    {
        var prefs = new DisplayPrefs().WithPalette(GameSystem.GameBoy, "Meadow");
        var before = prefs;
        Assert.Equal("Meadow", GameOverrides.EffectivePalette(prefs, new GameSettings(), GameSystem.GameBoy)!.Name);
        Assert.Null(GameOverrides.EffectivePalette(prefs, new GameSettings(), GameSystem.GameBoyColor));
        Assert.Equal("Ember", GameOverrides.EffectivePalette(prefs, new GameSettings { PaletteOverride = "Ember" }, GameSystem.GameBoy)!.Name);
        Assert.Null(GameOverrides.EffectivePalette(prefs, new GameSettings { PaletteOverride = GbPalettes.None }, GameSystem.GameBoy));
        Assert.Null(GameOverrides.EffectivePalette(prefs, new GameSettings { PaletteOverride = "Ember" }, GameSystem.GameBoyAdvance));
        Assert.Equal(before, prefs);
        Assert.Null(new DisplayPrefs().WithPalette(GameSystem.GameBoy, "Nope").PaletteGameBoy);
    }

    [Fact]
    public void SettingsRoundTripAndAnUntouchedFileHasNoPaletteField()
    {
        var store = new AppPrefsStore(root);
        store.Update(p => p with { Display = p.Display.WithFilter(GameSystem.GameBoy, HandheldFilter.Lcd) });
        Assert.DoesNotContain("Palette", File.ReadAllText(Path.Combine(root, AppPrefsStore.FileName)));
        store.Update(p => p with { Display = p.Display.WithPalette(GameSystem.GameBoyColor, "Berry") });
        Assert.Equal("Berry", new AppPrefsStore(root).Read().Display.PaletteGameBoyColor);
        store.Update(p => p with { Display = p.Display.WithPalette(GameSystem.GameBoyColor, "None") });
        Assert.DoesNotContain("Palette", File.ReadAllText(Path.Combine(root, AppPrefsStore.FileName)));

        var rom = Path.Combine(root, "red.gb");
        File.WriteAllBytes(rom, [1, 2, 3]);
        var games = new GameSettingsStore(root);
        games.SaveOverrides(rom, palette: "Slate");
        Assert.Equal("Slate", games.Read(rom).PaletteOverride);
        games.ResetOverrides(rom, palette: true);
        Assert.Null(games.Read(rom).PaletteOverride);
        Assert.DoesNotContain("Palette", File.ReadAllText(games.PathFor(rom)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void RemapMapsTheFourGreysExactlyAndLeavesTheSourceAlone(int format)
    {
        var greys = new byte[] { 0xFF, 0xAD, 0x52, 0x00 };
        var bpp = format == 1 ? 4 : 2;
        var src = new byte[4 * bpp];
        for (var i = 0; i < 4; i++)
        {
            var g = greys[i];
            if (format == 1)
            {
                src[i * 4] = g;
                src[(i * 4) + 1] = g;
                src[(i * 4) + 2] = g;
            }
            else if (format == 2)
            {
                var v = ((g * 31 / 255) << 11) | ((g * 63 / 255) << 5) | (g * 31 / 255);
                src[i * 2] = (byte)v;
                src[(i * 2) + 1] = (byte)(v >> 8);
            }
            else
            {
                var v = ((g * 31 / 255) << 10) | ((g * 31 / 255) << 5) | (g * 31 / 255);
                src[i * 2] = (byte)v;
                src[(i * 2) + 1] = (byte)(v >> 8);
            }
        }

        var copy = (byte[])src.Clone();
        var dst = new byte[src.Length];
        var palette = GbPalettes.Find("Meadow")!;
        GbPalettes.Remap(src, dst, 4, 1, 4 * bpp, format, palette);
        Assert.Equal(copy, src);

        var pixels = Enumerable.Range(0, 4).Select(i => Convert.ToHexString(dst, i * bpp, bpp)).ToArray();
        Assert.Equal(4, pixels.Distinct().Count());
        if (format == 1)
        {
            Assert.Equal(new byte[] { 0xC8, 0xF0, 0xE0 }, dst[..3]);
            Assert.Equal(new byte[] { 0x20, 0x38, 0x1C }, dst[12..15]);
        }
    }

    // V121-1 (review v1.20.1 minor 8): Gold and Silver are colour-capable, and mGBA still draws them in colour when started in the
    // Game Boy model (S441 real run: 7 colours, not four greys). The remap works on luma alone, so any frame ends up with palette colours only.
    [Fact]
    public void RemapTurnsAColoursFrameIntoPaletteColoursOnly()
    {
        uint[] colours = [0x94BAFF, 0x9CFB9C, 0x5AAAE7, 0x2182C6, 0x182031, 0xEFEBEF, 0x9C3021];
        var src = new byte[colours.Length * 4];
        for (var i = 0; i < colours.Length; i++)
        {
            src[i * 4] = (byte)colours[i];
            src[(i * 4) + 1] = (byte)(colours[i] >> 8);
            src[(i * 4) + 2] = (byte)(colours[i] >> 16);
        }

        var dst = new byte[src.Length];
        var palette = GbPalettes.Find("Tide")!;
        GbPalettes.Remap(src, dst, colours.Length, 1, src.Length, 1, palette);
        var allowed = palette.Colours.Select(c => (uint)(c & 0xFFFFFF)).ToHashSet();
        for (var i = 0; i < colours.Length; i++)
        {
            var got = dst[i * 4] | ((uint)dst[(i * 4) + 1] << 8) | ((uint)dst[(i * 4) + 2] << 16);
            Assert.Contains(got, allowed);
        }
    }

    // V121-1 (review v1.20.1 minor 9): a name this version does not know is stored as None, never as the unknown text, and reads back as no
    // palette / no border; a hand-written or newer-version file with an unknown name does the same at read time.
    [Fact]
    public void AnUnknownPaletteOrBorderNameIsStoredAsNoneAndRoundTrips()
    {
        var rom = Path.Combine(root, "gold.gbc");
        File.WriteAllBytes(rom, [1, 2, 3]);
        var games = new GameSettingsStore(root);
        games.SaveOverrides(rom, palette: "Nope", border: "Nope");
        var read = games.Read(rom);
        Assert.Equal(GbPalettes.None, read.PaletteOverride);
        Assert.Equal(ScreenBorders.None, read.BorderOverride);
        Assert.Null(GameOverrides.EffectivePalette(new DisplayPrefs().WithPalette(GameSystem.GameBoy, "Meadow"), read, GameSystem.GameBoy));
        Assert.Null(GameOverrides.EffectiveBorder(new DisplayPrefs(), read, GameSystem.GameBoyAdvance));

        games.SaveOverrides(rom, palette: "Berry");
        Assert.Equal("Berry", games.Read(rom).PaletteOverride);
        Assert.Equal(ScreenBorders.None, games.Read(rom).BorderOverride);

        var newer = new GameSettings { PaletteOverride = "FromTheFuture", BorderOverride = "FromTheFuture" };
        Assert.Null(GameOverrides.EffectivePalette(new DisplayPrefs(), newer, GameSystem.GameBoy));
        Assert.Null(GameOverrides.EffectiveBorder(new DisplayPrefs(), newer, GameSystem.GameBoyAdvance));
    }

    [Fact]
    public void OnlyOriginalModelRomsCanUseAPalette()
    {
        var rom = new byte[0x150];
        rom[0x143] = 0x80;
        Assert.True(GbPalettes.CanRunInOriginalModel(rom));
        rom[0x143] = 0x00;
        Assert.True(GbPalettes.CanRunInOriginalModel(rom));
        rom[0x143] = 0xC0;
        Assert.False(GbPalettes.CanRunInOriginalModel(rom));
        Assert.False(GbPalettes.CanRunInOriginalModel(new byte[10]));
    }
}
