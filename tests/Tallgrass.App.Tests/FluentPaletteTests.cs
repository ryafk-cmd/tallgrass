using System.Text.RegularExpressions;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V146-6a (editor audit TGU-15, TGU-13): the Fluent palette in App.axaml uses the Tg colours of Theme/Palette/Colours.axaml
/// (mapping in App.axaml's comment), and the TV screen styles take their font sizes from Type.axaml tokens. Source scan, no app needed.</summary>
public sealed class FluentPaletteTests
{
    private static readonly (string Fluent, string Tg)[] Pairs =
    [
        ("Accent", "TgColorAccent"), ("RegionColor", "TgColorBack"),
        ("AltHigh", "TgColorBack"), ("AltMediumHigh", "TgColorBack"), ("AltMedium", "TgColorBack"), ("AltMediumLow", "TgColorBack"), ("AltLow", "TgColorBack"),
        ("BaseHigh", "TgColorText"), ("BaseMediumHigh", "TgColorText"),
        ("ChromeLow", "TgColorSurface1"), ("ChromeMediumLow", "TgColorSurface1"),
        ("ListLow", "TgColorSurface2"), ("ListMedium", "TgColorSurface3"),
    ];

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Tallgrass.sln"))) return dir.FullName;
        throw new InvalidOperationException("Tallgrass.sln not found above " + AppContext.BaseDirectory);
    }

    private static string Src(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), "src", "Tallgrass.App", relative));

    /// <summary>The Color values of one ThemeDictionaries entry (Light or Dark) of Colours.axaml.</summary>
    private static Dictionary<string, string> TgColours(string variant)
    {
        var text = Src(Path.Combine("Theme", "Palette", "Colours.axaml"));
        var start = text.IndexOf($"<ResourceDictionary x:Key=\"{variant}\">", StringComparison.Ordinal);
        Assert.True(start >= 0, variant + " dictionary not found in Colours.axaml");
        var end = text.IndexOf("</ResourceDictionary>", start, StringComparison.Ordinal);
        return Regex.Matches(text[start..end], @"<Color x:Key=""(\w+)"">(#[0-9A-Fa-f]{6,8})</Color>")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.ToUpperInvariant());
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void FluentPaletteMatchesTgColours(string variant)
    {
        var app = Src("App.axaml");
        var palette = Regex.Match(app, $@"<ColorPaletteResources x:Key=""{variant}""(.*?)/>", RegexOptions.Singleline);
        Assert.True(palette.Success, variant + " palette not found in App.axaml");
        var tg = TgColours(variant);
        var wrong = new List<string>();
        foreach (var (fluent, key) in Pairs)
        {
            var value = Regex.Match(palette.Groups[1].Value, $@"\b{fluent}=""(#[0-9A-Fa-f]{{6,8}})""").Groups[1].Value.ToUpperInvariant();
            if (value != tg[key]) wrong.Add($"{variant} {fluent} {value} vs {key} {tg[key]}");
        }
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    [Fact]
    public void TvStylesUseFontTokens()
    {
        var theme = Src(Path.Combine("Theme", "Tallgrass.axaml"));
        var raw = Regex.Matches(theme, @"<Style Selector=""([^""]*\.(?:tv\w+|coverinitial)\b[^""]*)"">(.*?)</Style>", RegexOptions.Singleline)
            .Where(m => Regex.IsMatch(m.Groups[2].Value, @"Property=""(?:FontSize|LineHeight)"" Value=""\d"))
            .Select(m => m.Groups[1].Value)
            .ToList();
        Assert.True(raw.Count == 0, "numeric FontSize/LineHeight in: " + string.Join(", ", raw));
    }
}
