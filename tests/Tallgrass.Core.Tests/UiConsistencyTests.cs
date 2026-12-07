using System.Text.RegularExpressions;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V17-3: the design system is the only place that names a colour, font size, weight or opacity, and the theme choice
/// survives the play-style buttons.</summary>
public class UiConsistencyTests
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

    // JourneyCardRenderer draws a picture (fixed brand colours on purpose); Ui.cs only names classes; Theme/ is the design system;
    // App.axaml holds the FluentTheme palettes, which only FluentTheme itself can take (the same colours as Theme/, changed together).
    private static readonly string[] Exempt = ["JourneyCardRenderer.cs", "YearCardRenderer.cs", "TeamCardRenderer.cs", "Ui.cs", "App.axaml"];

    [Fact]
    public void NoPageNamesAColourFontSizeWeightOrOpacityItself()
    {
        var app = Path.Combine(RepoRoot(), "src", "Tallgrass.App");
        var files = Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".axaml", StringComparison.Ordinal))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "Theme" + Path.DirectorySeparatorChar))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
            .Where(f => !Exempt.Contains(Path.GetFileName(f)));
        var banned = new Regex(@"Color\.Parse|Color\.From|Brushes\.(?!Transparent)|\bFontSize\b|\bFontWeight\b|\bOpacity\b|\bForeground\s*=|#[0-9A-Fa-f]{6}\b");
        var offences = new List<string>();
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (banned.IsMatch(lines[i]))
                {
                    offences.Add($"{Path.GetRelativePath(app, file)}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        Assert.True(offences.Count == 0, "Hard-coded look outside Theme/: " + Environment.NewLine + string.Join(Environment.NewLine, offences));
    }

    [Fact]
    public void ThemeChoiceSurvivesPlayStyleAndResetToClassic()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-theme-").FullName;
        var store = new AppPrefsStore(dir);
        Assert.Equal(ThemeChoice.Dark, store.Read().Theme);

        store.Update(p => p with { Theme = ThemeChoice.Dark });
        Assert.Equal(ThemeChoice.Dark, store.Read().Theme);
        store.Choose(PlayStyle.Helper, "1.7.0");
        Assert.Equal(ThemeChoice.Dark, store.Read().Theme);
        store.ResetToClassic();
        Assert.Equal(ThemeChoice.Dark, store.Read().Theme);

        store.Update(p => p with { Theme = ThemeChoice.Light });
        Assert.Equal(ThemeChoice.Light, new AppPrefsStore(dir).Read().Theme);
    }

    [Fact]
    public void TextSizeSurvivesPlayStyleAndResetToClassic()
    {
        var dir = Directory.CreateTempSubdirectory("tallgrass-textsize-").FullName;
        var store = new AppPrefsStore(dir);
        Assert.Equal(TextSizeChoice.Normal, store.Read().TextSize);

        store.Update(p => p with { TextSize = TextSizeChoice.Larger });
        store.Choose(PlayStyle.Helper, "1.7.0");
        Assert.Equal(TextSizeChoice.Larger, store.Read().TextSize);
        store.ResetToClassic();
        Assert.Equal(TextSizeChoice.Larger, new AppPrefsStore(dir).Read().TextSize);
    }
}
