using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V1201-4: the four screen borders, the pure rectangle layout, the resolver and the stored settings.</summary>
public class ScreenBordersTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("tallgrass-borders-").FullName;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static bool Overlaps(BorderRect r, PictureRect p) =>
        r.X < p.X + p.W && p.X < r.X + r.W && r.Y < p.Y + p.H && p.Y < r.Y + r.H;

    public static TheoryData<string, int, int, int, int> Layouts() => new()
    {
        // border, window w, window h, picture w, picture h (picture centred, integer scale)
        { "Frame", 1100, 700, 480, 432 },
        { "Meadow", 1100, 700, 480, 432 },
        { "Dusk", 1500, 900, 960, 864 },
        { "Checks", 1920, 1080, 960, 864 },
        { "Checks", 1920, 1080, 1440, 864 },
    };

    [Theory]
    [MemberData(nameof(Layouts))]
    public void RectsNeverTouchThePictureAndStayInsideTheWindow(string name, int ww, int wh, int pw, int ph)
    {
        var pic = new PictureRect((ww - pw) / 2, (wh - ph) / 2, pw, ph);
        var rects = ScreenBorders.Rects(ScreenBorders.Find(name), ww, wh, pic, 3);
        Assert.NotEmpty(rects);
        foreach (var r in rects)
        {
            Assert.True(r.W > 0 && r.H > 0);
            Assert.True(r.X >= 0 && r.Y >= 0 && r.X + r.W <= ww && r.Y + r.H <= wh, $"{name} {r}");
            Assert.False(Overlaps(r, pic), $"{name} {r}");
        }
    }

    [Fact]
    public void NoneAndAnExactFitDrawNothing()
    {
        var pic = new PictureRect(100, 100, 400, 300);
        Assert.Empty(ScreenBorders.Rects(null, 600, 500, pic, 2));
        Assert.Empty(ScreenBorders.Rects(ScreenBorders.Find("Dusk"), 160, 144, new PictureRect(0, 0, 160, 144), 1));
        foreach (var b in ScreenBorders.All)
        {
            Assert.Empty(ScreenBorders.Rects(b, 160, 144, new PictureRect(0, 0, 160, 144), 1));
        }
    }

    [Fact]
    public void ALayoutIsTheSameTwice()
    {
        var pic = new PictureRect(310, 134, 480, 432);
        foreach (var b in ScreenBorders.All)
        {
            Assert.Equal(ScreenBorders.Rects(b, 1100, 700, pic, 3), ScreenBorders.Rects(b, 1100, 700, pic, 3));
        }
    }

    [Fact]
    public void AThinMarginShowsOnlyTheFrameLine()
    {
        // 6 px margin all round: under MinBand, so the patterns draw nothing but the Frame's edge still shows.
        var pic = new PictureRect(6, 6, 488, 388);
        Assert.Empty(ScreenBorders.Rects(ScreenBorders.Find("Meadow"), 500, 400, pic, 2));
        Assert.Empty(ScreenBorders.Rects(ScreenBorders.Find("Dusk"), 500, 400, pic, 2));
        Assert.Empty(ScreenBorders.Rects(ScreenBorders.Find("Checks"), 500, 400, pic, 2));
        var frame = ScreenBorders.Rects(ScreenBorders.Find("Frame"), 500, 400, pic, 2);
        Assert.NotEmpty(frame);
        Assert.All(frame, r => Assert.False(Overlaps(r, pic)));
    }

    [Fact]
    public void PatternsAreAnchoredToTheWindowCentre()
    {
        // The same cell, counted from the centre, has the same colour when the window grows by whole cells on both sides.
        const int unit = 2;
        const int cell = ScreenBorders.CellUnits * unit;
        var small = ScreenBorders.Rects(ScreenBorders.Find("Checks"), 600, 400, new PictureRect(200, 100, 200, 200), unit);
        var big = ScreenBorders.Rects(ScreenBorders.Find("Checks"), 600 + (4 * cell), 400 + (2 * cell), new PictureRect(200 + (2 * cell), 100 + cell, 200, 200), unit);

        uint ColourAt(IReadOnlyList<BorderRect> rects, int x, int y) => rects.Last(r => x >= r.X && x < r.X + r.W && y >= r.Y && y < r.Y + r.H).Colour;

        foreach (var (dx, dy) in new[] { (-250, -150), (150, 160), (-290, 100), (260, -190) })
        {
            // centre of the small window is (300,200); the same offset in the big window is from (300+2*cell, 200+cell).
            Assert.Equal(ColourAt(small, 300 + dx, 200 + dy), ColourAt(big, 300 + (2 * cell) + dx, 200 + cell + dy));
        }
    }

    [Fact]
    public void BordersUseOnlyTheirOwnColoursAndAreNotAllOneColour()
    {
        var pic = new PictureRect(250, 100, 600, 500);
        foreach (var name in new[] { "Meadow", "Dusk", "Checks" })
        {
            var colours = ScreenBorders.Rects(ScreenBorders.Find(name), 1100, 700, pic, 2).Select(r => r.Colour).Distinct().ToList();
            Assert.True(colours.Count >= 2, name);
        }
    }

    [Fact]
    public void FindIsTolerantAndNoneIsNull()
    {
        Assert.Equal(4, ScreenBorders.All.Count);
        Assert.Equal(4, ScreenBorders.All.Select(b => b.Name).Distinct().Count());
        Assert.Null(ScreenBorders.Find(null));
        Assert.Null(ScreenBorders.Find("None"));
        Assert.Null(ScreenBorders.Find("Nope"));
        Assert.Equal("Dusk", ScreenBorders.Find("dusk")!.Name);
        Assert.Equal("None", ScreenBorders.Label(null));
    }

    [Fact]
    public void ResolverGameWinsNullFallsBackAndPrefsAreUnchanged()
    {
        var prefs = new DisplayPrefs().WithBorder(GameSystem.GameBoyAdvance, "Frame");
        var before = prefs;
        Assert.Equal("Frame", GameOverrides.EffectiveBorder(prefs, new GameSettings(), GameSystem.GameBoyAdvance)!.Name);
        Assert.Null(GameOverrides.EffectiveBorder(prefs, new GameSettings(), GameSystem.NintendoDS));
        Assert.Equal("Dusk", GameOverrides.EffectiveBorder(prefs, new GameSettings { BorderOverride = "Dusk" }, GameSystem.GameBoyAdvance)!.Name);
        Assert.Null(GameOverrides.EffectiveBorder(prefs, new GameSettings { BorderOverride = ScreenBorders.None }, GameSystem.GameBoyAdvance));
        Assert.Equal(before, prefs);
        Assert.Null(new DisplayPrefs().WithBorder(GameSystem.NintendoDS, "Nope").BorderNintendoDS);
        Assert.True(GameOverrides.HasAny(new GameSettings { BorderOverride = "None" }));
    }

    [Fact]
    public void SettingsRoundTripAndAnUntouchedFileHasNoBorderField()
    {
        var store = new AppPrefsStore(root);
        store.Update(p => p with { Display = p.Display.WithFilter(GameSystem.GameBoy, HandheldFilter.Lcd) });
        Assert.DoesNotContain("Border", File.ReadAllText(Path.Combine(root, AppPrefsStore.FileName)));
        foreach (var system in new[] { GameSystem.GameBoy, GameSystem.GameBoyColor, GameSystem.GameBoyAdvance, GameSystem.NintendoDS, GameSystem.Nintendo3DS })
        {
            store.Update(p => p with { Display = p.Display.WithBorder(system, "Checks") });
            Assert.Equal("Checks", new AppPrefsStore(root).Read().Display.BorderFor(system));
            store.Update(p => p with { Display = p.Display.WithBorder(system, "None") });
        }

        Assert.DoesNotContain("Border", File.ReadAllText(Path.Combine(root, AppPrefsStore.FileName)));

        var rom = Path.Combine(root, "emerald.gba");
        File.WriteAllBytes(rom, [1, 2, 3]);
        var games = new GameSettingsStore(root);
        games.SaveOverrides(rom, border: "Meadow");
        Assert.Equal("Meadow", games.Read(rom).BorderOverride);
        games.SaveOverrides(rom, border: "Bogus");
        Assert.Equal("None", games.Read(rom).BorderOverride);
        games.ResetOverrides(rom, border: true);
        Assert.Null(games.Read(rom).BorderOverride);
        Assert.DoesNotContain("Border", File.ReadAllText(games.PathFor(rom)));
    }
}
