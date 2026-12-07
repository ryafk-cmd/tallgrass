using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V115-QA3 (check C4): the WCAG maths and the per-game accent label picker.</summary>
public class ContrastTests
{
    [Fact]
    public void RatioMatchesTheWcagReferenceValues()
    {
        Assert.Equal(21.0, Contrast.Ratio("#000000", "#FFFFFF"), 6);
        Assert.Equal(1.0, Contrast.Ratio("#3DDC97", "#3DDC97"), 6);
        Assert.Equal(4.48, Contrast.Ratio("#777777", "#FFFFFF"), 2);   // the classic grey 777 on white
        Assert.Equal(Contrast.Ratio("#123456", "#ABCDEF"), Contrast.Ratio("#ABCDEF", "#123456"), 9);
    }

    [Fact]
    public void OverBlendsAnAlphaColourOntoItsBackground()
    {
        Assert.Equal("#808080", Contrast.Over("#80FFFFFF", "#000000"));
        Assert.Equal("#123456", Contrast.Over("#123456", "#FFFFFF"));
        Assert.Equal("#FFFFFF", Contrast.Over("#00112233", "#FFFFFF"));
        Assert.Throws<FormatException>(() => Contrast.Parse("#12345"));
    }

    [Fact]
    public void EveryGameAccentGetsALabelColourReaching4Point5()
    {
        Assert.True(GameAccent.All.Count >= 20);
        foreach (var accent in GameAccent.All)
        {
            var label = Contrast.LabelOn(accent);
            var other = label == Contrast.DarkLabel ? Contrast.LightLabel : Contrast.DarkLabel;
            Assert.True(Contrast.Ratio(label, accent) >= 4.5, $"{accent}: label {label} only {Contrast.Ratio(label, accent):0.00}");
            Assert.True(Contrast.Ratio(label, accent) >= Contrast.Ratio(other, accent), $"{accent}: the other label contrasts more");
        }
    }

    [Theory]
    [InlineData("#F2C83A")]   // Electric
    [InlineData("#7FD8E8")]   // Ice
    [InlineData("#C2C0A0")]   // Normal
    [InlineData("#8FA8F0")]   // Flying
    public void ReadableDarkensAPaleColourTo4Point5OnALightCard(string colour)
    {
        Assert.True(Contrast.Ratio(colour, "#E3E9E5") < 4.5);
        var text = Contrast.Readable(colour, "#E3E9E5");
        Assert.True(Contrast.Ratio(text, "#E3E9E5") >= 4.5, $"{colour} -> {text}: {Contrast.Ratio(text, "#E3E9E5"):0.00}");
        Assert.True(Contrast.Ratio(text, "#E3E9E5") < 7, $"{colour} -> {text}: darkened further than needed");
    }

    [Fact]
    public void ReadableLeavesAColourThatAlreadyReadsAlone()
    {
        Assert.Equal("#1E7F52", Contrast.Readable("#1E7F52", "#FFFFFF"));
        Assert.Equal("#1E7F52", Contrast.Readable("#FF1E7F52", "#FFFFFF"));
    }

    [Fact]
    public void ReadableOnDarkLightensTheDarkTypeColourToFourPointFive()
    {
        // V142-6: the Dark type's #8B7B72 read 3.0:1 on the lightest Dark card; every other type colour already reads and stays as it is.
        var tinted = Contrast.Over("#268B7B72", "#202936");
        Assert.True(Contrast.Ratio("#8B7B72", tinted) < 4.5);
        var lifted = Contrast.ReadableOnDark("#8B7B72", tinted);
        Assert.NotEqual("#8B7B72", lifted);
        Assert.True(Contrast.Ratio(lifted, tinted) >= 4.5);
        Assert.Equal("#F2C83A", Contrast.ReadableOnDark("#F2C83A", "#202936"));
    }

    [Fact]
    public void PlatinumLavenderGetsADarkLabelNotWhite()
    {
        Assert.True(Contrast.Ratio(Contrast.LightLabel, GameAccent.For("Pokémon Platinum Version")) < 4.5);   // D-41: why white fails
        Assert.Equal(Contrast.DarkLabel, GameAccent.LabelFor("Pokémon Platinum Version"));
        Assert.Equal(Contrast.DarkLabel, GameAccent.LabelFor(null));   // Emerald default
    }
}
