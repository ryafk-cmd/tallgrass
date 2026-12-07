using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-25 A1: the handheld look model and its mGBA core options (plans/V200-25.md section 3).</summary>
public sealed class HandheldLookTests
{
    private static readonly GameSystem[] Handhelds = [GameSystem.GameBoy, GameSystem.GameBoyColor, GameSystem.GameBoyAdvance];

    [Fact]
    public void DefaultsSendNothing()
    {
        var look = HandheldLookChoice.Default;
        Assert.Equal(ColourCorrection.Off, look.Colour);
        Assert.Equal(FrameBlending.Off, look.Blending);
        Assert.Equal(ScaleMode.WholePixels, look.Scale);
        foreach (var system in Enum.GetValues<GameSystem>())
        {
            Assert.Empty(HandheldLook.CoreOptions(system, look));
        }
    }

    [Fact]
    public void GbaColourIsGba()
    {
        var options = HandheldLook.CoreOptions(GameSystem.GameBoyAdvance, HandheldLookChoice.Default with { Colour = ColourCorrection.On });
        Assert.Equal("GBA", Assert.Single(options, p => p.Key == HandheldLook.ColourKey).Value);
        Assert.Single(options);
    }

    [Fact]
    public void GbcColourIsGbc()
    {
        var options = HandheldLook.CoreOptions(GameSystem.GameBoyColor, HandheldLookChoice.Default with { Colour = ColourCorrection.On });
        Assert.Equal("GBC", Assert.Single(options, p => p.Key == HandheldLook.ColourKey).Value);
        Assert.Single(options);
    }

    [Fact]
    public void GbGetsNoColour()
    {
        var options = HandheldLook.CoreOptions(GameSystem.GameBoy, HandheldLookChoice.Default with { Colour = ColourCorrection.On });
        Assert.Empty(options);
    }

    [Theory]
    [InlineData(FrameBlending.Simple, "mix")]
    [InlineData(FrameBlending.Smart, "mix_smart")]
    [InlineData(FrameBlending.LcdGhosting, "lcd_ghosting")]
    [InlineData(FrameBlending.LcdGhostingFast, "lcd_ghosting_fast")]
    public void EachBlendingValue(FrameBlending blending, string expected)
    {
        foreach (var system in Handhelds)
        {
            var options = HandheldLook.CoreOptions(system, HandheldLookChoice.Default with { Blending = blending });
            Assert.Equal(expected, Assert.Single(options).Value);
            Assert.Equal(HandheldLook.BlendingKey, Assert.Single(options).Key);
        }

        Assert.Empty(HandheldLook.CoreOptions(GameSystem.GameBoyAdvance, HandheldLookChoice.Default with { Blending = FrameBlending.Off }));
    }

    [Fact]
    public void PrinterCoreGetsNothing()
    {
        // V200-25b (D10): the Game Boy Printer session runs gambatte, which has no mGBA keys.
        var all = new HandheldLookChoice(ColourCorrection.On, FrameBlending.Smart, ScaleMode.SharpBilinear);
        foreach (var system in Handhelds)
        {
            Assert.Empty(HandheldLook.CoreOptions(system, all, printerCore: true));
            Assert.NotEmpty(HandheldLook.CoreOptions(system, all, printerCore: false));
        }
    }

    [Fact]
    public void DsAnd3dsGetNothing()
    {
        var all = new HandheldLookChoice(ColourCorrection.On, FrameBlending.Smart, ScaleMode.SharpBilinear);
        Assert.Empty(HandheldLook.CoreOptions(GameSystem.NintendoDS, all));
        Assert.Empty(HandheldLook.CoreOptions(GameSystem.Nintendo3DS, all));
        Assert.False(HandheldLook.HasLook(GameSystem.NintendoDS));
        Assert.False(HandheldLook.HasLook(GameSystem.Nintendo3DS));
        Assert.All(Handhelds, s => Assert.True(HandheldLook.HasLook(s)));
    }

    [Fact]
    public void LabelsNamed()
    {
        foreach (var c in Enum.GetValues<ColourCorrection>())
        {
            Assert.False(string.IsNullOrWhiteSpace(HandheldLook.Label(c)));
        }

        var blendLabels = Enum.GetValues<FrameBlending>().Select(HandheldLook.Label).ToList();
        Assert.Equal(blendLabels.Count, blendLabels.Distinct().Count());
        var scaleLabels = Enum.GetValues<ScaleMode>().Select(HandheldLook.Label).ToList();
        Assert.Equal(scaleLabels.Count, scaleLabels.Distinct().Count());
        Assert.Equal("Whole pixels", HandheldLook.Label(ScaleMode.WholePixels));
        Assert.Equal("Fill", HandheldLook.Label(ScaleMode.Fit));
        Assert.Equal("Sharp fill", HandheldLook.Label(ScaleMode.SharpBilinear));
        Assert.Equal("colour Off, blending Off, scale Whole pixels", HandheldLook.Label(HandheldLookChoice.Default));
        Assert.True(HandheldLook.PlayerReadsLook);
    }

    [Fact]
    public void LcdFollowsGameOverride()
    {
        var prefs = new DisplayPrefs();
        var settings = new GameSettings { FilterOverride = HandheldFilter.Lcd };
        Assert.True(HandheldLook.LcdEffect(GameOverrides.EffectiveFilter(prefs, settings, GameSystem.GameBoyAdvance)));
        Assert.False(HandheldLook.LcdEffect(GameOverrides.EffectiveFilter(prefs, new GameSettings(), GameSystem.GameBoyAdvance)));
        var lcdEverywhere = prefs.WithFilter(GameSystem.GameBoyAdvance, HandheldFilter.Lcd);
        Assert.False(HandheldLook.LcdEffect(GameOverrides.EffectiveFilter(lcdEverywhere, new GameSettings { FilterOverride = HandheldFilter.None }, GameSystem.GameBoyAdvance)));
        Assert.False(HandheldLook.LcdEffect(HandheldFilter.Crt));
    }

    /// <summary>Every key and value the mapper can send is a string in the pinned mGBA dll (cores/ is git-ignored: a missing dll
    /// fails, naming the searched paths, so the check never passes silently).</summary>
    [Fact]
    public void KeysAndValuesAreInPinnedMgba()
    {
        var searched = new List<string>();
        string? core = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && core is null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "cores", SystemCores.MgbaFileName);
            searched.Add(candidate);
            core = File.Exists(candidate) ? candidate : null;
        }

        Assert.True(core is not null, "pinned mGBA dll missing (git-ignored cores/); searched: " + string.Join("; ", searched));
        var text = Encoding.Latin1.GetString(File.ReadAllBytes(core!));
        var pairs = new HashSet<KeyValuePair<string, string>>();
        foreach (var system in Handhelds)
        {
            foreach (var colour in Enum.GetValues<ColourCorrection>())
            {
                foreach (var blending in Enum.GetValues<FrameBlending>())
                {
                    foreach (var pair in HandheldLook.CoreOptions(system, new HandheldLookChoice(colour, blending, ScaleMode.WholePixels)))
                    {
                        pairs.Add(pair);
                    }
                }
            }
        }

        Assert.Equal(6, pairs.Count);
        foreach (var (key, value) in pairs)
        {
            Assert.Contains("\0" + key + "\0", text, StringComparison.Ordinal);
            Assert.Contains("\0" + value + "\0", text, StringComparison.Ordinal);
        }
    }
}
