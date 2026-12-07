using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V119-9: theme packs are data only; bad packs are rejected with a reason.</summary>
public sealed class ThemePackTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tallgrass-themes-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, true);
        GC.SuppressFinalize(this);
    }

    private void Pack(string folder, string json)
    {
        var dir = Path.Combine(ThemePacks.Folder(_root), folder);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, ThemePacks.FileName), json);
    }

    private const string Good = """
        {
          "name": "Sunset",
          "base": "dark",
          "font": "Segoe UI",
          "colors": {
            "TgColorBack": "#1A1020",
            "TgColorText": "#FFF1E6",
            "TgColorAccent": "#FF8A4C"
          }
        }
        """;

    [Fact]
    public void ValidPackLoadsWithNameBaseFontAndDerivedColours()
    {
        Pack("sunset", Good);
        var p = Assert.Single(ThemePacks.Load(_root));
        Assert.True(p.IsUsable);
        Assert.Equal("Sunset", p.Name);
        Assert.Equal("sunset", p.Folder);
        Assert.True(p.Dark);
        Assert.Equal("Segoe UI", p.Font);
        Assert.Equal("#FF8A4C", p.Colours["TgColorAccent"]);
        Assert.True(p.Colours.ContainsKey("TgColorAccentWash"));
        Assert.True(p.Colours.ContainsKey("TgColorOnAccent"));
        Assert.True(p.Colours.ContainsKey("TgColorHairline"));
        Assert.Null(p.Warning);
        Assert.Equal("sunset", ThemePacks.Find(_root, "SUNSET")!.Folder);
    }

    [Fact]
    public void MissingThemesFolderIsAnEmptyList() => Assert.Empty(ThemePacks.Load(_root));

    [Fact]
    public void ExplicitDerivedColourIsKept()
    {
        Pack("own", """{ "colors": { "TgColorAccent": "#FF8A4C", "TgColorAccentWash": "#22FFFFFF" } }""");
        Assert.Equal("#22FFFFFF", ThemePacks.Find(_root, "own")!.Colours["TgColorAccentWash"]);
    }

    [Fact]
    public void UnknownColourKeyIsRejectedWithItsLine()
    {
        Pack("bad", "{\n  \"colors\": {\n    \"TgColorNope\": \"#FFFFFF\"\n  }\n}");
        var p = Assert.Single(ThemePacks.Load(_root));
        Assert.False(p.IsUsable);
        Assert.Contains("Line 3", p.Error);
        Assert.Contains("TgColorNope", p.Error);
        Assert.Null(ThemePacks.Find(_root, "bad"));
    }

    [Fact]
    public void UnknownTopLevelKeyIsRejected()
    {
        Pack("bad", """{ "script": "x", "colors": { "TgColorAccent": "#FFFFFF" } }""");
        Assert.Contains("not a theme setting", Assert.Single(ThemePacks.Load(_root)).Error);
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#FFF")]
    [InlineData("#GGGGGG")]
    [InlineData("rgb(1,2,3)")]
    public void BadColourIsRejected(string value)
    {
        Pack("bad", "{ \"colors\": { \"TgColorAccent\": \"" + value + "\" } }");
        Assert.Contains("must be a colour", Assert.Single(ThemePacks.Load(_root)).Error);
    }

    [Theory]
    [InlineData("C:\\Windows\\Fonts\\x.ttf")]
    [InlineData("Arial;calc")]
    [InlineData("../evil")]
    public void BadFontIsRejected(string value)
    {
        Pack("bad", "{ \"font\": \"" + value.Replace("\\", "\\\\") + "\" }");
        Assert.Contains("font must be", Assert.Single(ThemePacks.Load(_root)).Error);
    }

    [Fact]
    public void BadBaseIsRejected()
    {
        Pack("bad", """{ "base": "neon", "colors": { "TgColorAccent": "#FFFFFF" } }""");
        Assert.Contains("base must be", Assert.Single(ThemePacks.Load(_root)).Error);
    }

    [Fact]
    public void BrokenJsonIsRejectedWithALineNumber()
    {
        Pack("bad", "{\n  \"colors\": {\n    \"TgColorAccent\": \n  }\n}");
        var p = Assert.Single(ThemePacks.Load(_root));
        Assert.False(p.IsUsable);
        Assert.Contains("Not valid JSON (line", p.Error);
    }

    [Fact]
    public void CommentsAndTrailingCommasAreNotAccepted()
    {
        Pack("c1", "{ // hi\n \"colors\": { \"TgColorAccent\": \"#FFFFFF\" } }");
        Pack("c2", """{ "colors": { "TgColorAccent": "#FFFFFF", } }""");
        Assert.All(ThemePacks.Load(_root), p => Assert.False(p.IsUsable));
    }

    [Fact]
    public void OversizeFileIsRejectedWithoutBeingParsed()
    {
        Pack("big", "{ \"name\": \"" + new string('x', (int)ThemePacks.MaxBytes + 10) + "\" }");
        Assert.Contains("bigger than", Assert.Single(ThemePacks.Load(_root)).Error);
    }

    [Fact]
    public void EmptyPackAndMissingFileAreRejected()
    {
        Pack("empty", """{ "name": "Nothing" }""");
        Directory.CreateDirectory(Path.Combine(ThemePacks.Folder(_root), "nofile"));
        var packs = ThemePacks.Load(_root);
        Assert.Equal(2, packs.Count);
        Assert.All(packs, p => Assert.False(p.IsUsable));
        Assert.Contains(packs, p => p.Error!.Contains("would change nothing"));
        Assert.Contains(packs, p => p.Error!.Contains("No theme.json"));
    }

    [Fact]
    public void LowContrastTextLoadsWithAWarning()
    {
        Pack("dim", """{ "base": "dark", "colors": { "TgColorBack": "#202020", "TgColorText": "#303030" } }""");
        var p = ThemePacks.Find(_root, "dim")!;
        Assert.True(p.IsUsable);
        Assert.Contains("4.5:1", p.Warning);
    }

    [Fact]
    public void LightBaseIsReadAndNameFallsBackToTheFolder()
    {
        Pack("paper", """{ "base": "light", "colors": { "TgColorAccent": "#1E7F52" } }""");
        var p = ThemePacks.Find(_root, "paper")!;
        Assert.False(p.Dark);
        Assert.Equal("paper", p.Name);
    }

    [Fact]
    public void PrefsKeepThePackThroughAStyleChangeAndResetClearsIt()
    {
        var store = new AppPrefsStore(_root);
        Assert.Equal("", store.Read().ThemePackFolder);
        store.SetThemePack("  sunset ");
        Assert.Equal("sunset", store.Read().ThemePackFolder);
        store.Choose(PlayStyle.Helper, "1.19.0");
        Assert.Equal("sunset", store.Read().ThemePackFolder);
        store.ResetToClassic();
        Assert.Equal("", store.Read().ThemePackFolder);
    }

    [Fact]
    public void CatalogueAndSettingsIndexKnowThemePacks()
    {
        var f = FeatureCatalogue.Find("theme-packs")!;
        Assert.Equal(FeatureHome.Settings, f.Home);
        Assert.Equal(FeatureKind.Comfort, f.Kind);
        Assert.Contains(SettingsIndex.All, s => s.Id == "theme-packs");
    }
}
