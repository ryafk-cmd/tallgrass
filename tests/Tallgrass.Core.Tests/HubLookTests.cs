using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-4a: the Hub tokens, the bundled font and the per-game accent table.</summary>
public class HubLookTests
{
    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Tallgrass.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.NotNull(dir);
        return dir;
    }

    [Theory]
    [InlineData("Pokémon Emerald", "#3DDC97")]
    [InlineData("Pokemon Crystal (Rev 1)", "#6FE3F0")]
    [InlineData("Pokémon FireRed Version", "#FF6A4D")]
    [InlineData("Pokémon Black 2", "#6CC7FF")]
    [InlineData("Some Unknown Hack", GameAccent.Default)]
    [InlineData(null, GameAccent.Default)]
    public void EachGameHasItsAccentAndUnknownOnesGetEmerald(string? title, string expected) =>
        Assert.Equal(expected, GameAccent.For(title));

    [Fact]
    public void EveryAccentIsAHexColourWithReadableContrastOnTheHubGround()
    {
        foreach (var title in new[] { "Red", "Blue", "Yellow", "Gold", "Silver", "Crystal", "Ruby", "Sapphire", "Emerald", "FireRed", "LeafGreen",
                     "Diamond", "Pearl", "Platinum", "HeartGold", "SoulSilver", "Black", "White", "Black 2", "White 2", "X", "Y",
                     "Omega Ruby", "Alpha Sapphire", "Sun", "Moon", "Ultra Sun", "Ultra Moon" })
        {
            var hex = GameAccent.For("Pokémon " + title);
            Assert.Matches("^#[0-9A-F]{6}$", hex);
            Assert.True(Contrast(hex, "#07090C") >= 4.5, $"{title} {hex} contrast {Contrast(hex, "#07090C"):0.0}");
        }
    }

    [Fact]
    public void ThemeFileHoldsTheHubTokensAndFontIsBundled()
    {
        var root = RepoRoot();
        var theme = string.Concat(Directory.GetFiles(Path.Combine(root, "src", "Tallgrass.App", "Theme"), "*.axaml", SearchOption.AllDirectories).Select(File.ReadAllText));
        foreach (var token in new[] { "#07090C", "#F3F6F8", "#B0BBC6", "#C9D3DC", "#8C12161C", "#1FFFFFFF", "#3DDC97", "Plus Jakarta Sans", "Segoe UI Variable" })
        {
            Assert.Contains(token, theme);
        }

        var fonts = Path.Combine(root, "src", "Tallgrass.App", "Assets", "Fonts");
        foreach (var weight in new[] { "Regular", "Medium", "SemiBold", "Bold" })
        {
            Assert.True(File.Exists(Path.Combine(fonts, $"PlusJakartaSans-{weight}.ttf")), weight);
        }

        Assert.True(File.Exists(Path.Combine(fonts, "OFL-PlusJakartaSans.txt")));
        Assert.Contains("Plus Jakarta Sans", File.ReadAllText(Path.Combine(root, "tools", "DOWNLOADS.md")));
        Assert.False(File.Exists(Path.Combine(root, "src", "Tallgrass.App", "LookPreview.cs")));
    }

    [Fact]
    public void HubDarkIsTheDefaultTheme()
    {
        var store = new AppPrefsStore(Directory.CreateTempSubdirectory("tallgrass-hub-").FullName);
        Assert.Equal(ThemeChoice.Dark, store.Read().Theme);
    }

    private static double Luminance(string hex)
    {
        double Channel(int shift)
        {
            var c = ((Convert.ToInt32(hex[1..], 16) >> shift) & 0xFF) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(16) + 0.7152 * Channel(8) + 0.0722 * Channel(0);
    }

    private static double Contrast(string a, string b)
    {
        var (hi, lo) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (hi + 0.05) / (lo + 0.05);
    }
}
