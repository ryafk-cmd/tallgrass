using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-10: which files are art, cover or hero, and which game a file belongs to by name.</summary>
public sealed class CustomArtTests
{
    private static LibraryEntry Game(string title, string file, string sha) =>
        new(GameSystem.GameBoyAdvance, title, "BPEE", "USA", 3, "GameBoyAdvance/" + file, sha, DateTimeOffset.UtcNow, file);

    [Theory]
    [InlineData("Pokémon - FireRed Version (USA)_hero.png", "firered")]
    [InlineData("Pokemon FireRed.jpg", "firered")]
    [InlineData("fire red cover.webp", "firered")]
    [InlineData("Pokémon Emerald Version", "emerald")]
    [InlineData("Emerald [!] (Rev 1).png", "emerald")]
    [InlineData("Black 2.png", "black2")]
    public void KeyFoldsNamesToTheGameWord(string name, string key) => Assert.Equal(key, CustomArt.Key(name));

    [Theory]
    [InlineData("a.png", true)]
    [InlineData("a.JPG", true)]
    [InlineData("a.jpeg", true)]
    [InlineData("a.webp", true)]
    [InlineData("a.gif", false)]
    [InlineData("a.gba", false)]
    public void OnlyPngJpgAndWebpAreArt(string name, bool art) => Assert.Equal(art, CustomArt.IsArtFile(name));

    [Fact]
    public void HeroComesFromTheNameOrAWideShape()
    {
        Assert.Equal(ArtKind.Hero, CustomArt.KindFor("Emerald_hero.png", 600, 900));
        Assert.Equal(ArtKind.Hero, CustomArt.KindFor("Emerald background.jpg", 600, 900));
        Assert.Equal(ArtKind.Hero, CustomArt.KindFor("Emerald.png", 920, 430));
        Assert.Equal(ArtKind.Cover, CustomArt.KindFor("Emerald.png", 600, 900));
        Assert.Equal(ArtKind.Cover, CustomArt.KindFor("Emerald grid.png", 920, 430));
    }

    [Fact]
    public void SizeLimitsRefuseIconsHugePicturesAndBigFiles()
    {
        Assert.Null(CustomArt.SizeProblem(1000, 600, 900));
        Assert.NotNull(CustomArt.SizeProblem(1000, 32, 32));
        Assert.NotNull(CustomArt.SizeProblem(1000, 20000, 900));
        Assert.NotNull(CustomArt.SizeProblem(CustomArt.MaxFileBytes + 1, 600, 900));
    }

    [Fact]
    public void FilesMatchGamesByTitleFileNameOrSha()
    {
        var emerald = Game("Pokémon Emerald Version", "Pokemon - Emerald Version (USA, Europe).gba", "AAAA");
        var fireRed = Game("Pokémon FireRed Version", "Pokemon - FireRed Version (USA).gba", "BBBB");
        var fireRedRev = Game("Pokémon FireRed Version", "Pokemon - FireRed Version (USA) (Rev 1).gba", "CCCC");
        var r = CustomArt.Match(["C:/art/Emerald.png", "C:/art/FireRed_hero.jpg", "C:/art/bbbb.webp", "C:/art/Zelda.png", "C:/art/notes.txt"],
            [emerald, fireRed, fireRedRev]);
        Assert.Contains(("C:/art/Emerald.png", emerald), r.Matched);
        Assert.Contains(("C:/art/FireRed_hero.jpg", fireRed), r.Matched);
        Assert.Contains(("C:/art/FireRed_hero.jpg", fireRedRev), r.Matched); // twin dumps share the art
        Assert.Contains(("C:/art/bbbb.webp", fireRed), r.Matched);
        Assert.DoesNotContain(r.Matched, m => m.File == "C:/art/bbbb.webp" && m.Entry == fireRedRev); // a SHA name is one game only
        Assert.Equal(["C:/art/Zelda.png"], r.Unmatched);
        Assert.Equal(4, r.Matched.Count);
    }

    [Fact]
    public void ResetDeletesCoverAndHero()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-art-").FullName;
        try
        {
            var game = Game("Pokémon Emerald Version", "e.gba", "AAAA");
            var png = PngWriter.Write(new byte[64 * 96 * 3], 64, 96);
            Assert.True(CustomCover.SavePng(dir, game, png));
            Assert.True(CustomCover.SaveHeroPng(dir, game, png));
            Assert.True(CustomArt.HasHero(dir, game));
            Assert.False(File.Exists(CustomCover.PathFor(dir, game) + ".tmp"));
            Assert.True(CustomCover.Reset(dir, game));
            Assert.False(CustomCover.Exists(dir, game));
            Assert.False(CustomArt.HasHero(dir, game));
            Assert.False(CustomCover.SaveHeroPng(dir, game, [1, 2, 3]));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
