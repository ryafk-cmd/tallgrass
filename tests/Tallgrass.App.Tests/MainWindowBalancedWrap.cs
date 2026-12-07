using Avalonia;
using Avalonia.Controls;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V137-4: BalancedWrapPanel deals chips evenly over the rows a plain wrap would use. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class MainWindowBalancedWrapTests : HeadlessTestBase
{
    private static List<Border> Chips(BalancedWrapPanel panel, int count, double width)
    {
        var chips = new List<Border>();
        for (var i = 0; i < count; i++)
        {
            var chip = new Border { Width = width, Height = 44 };
            chips.Add(chip);
            panel.Children.Add(chip);
        }

        return chips;
    }

    [Fact]
    public void TheBalancedWrapPanelDealsTenChipsFiveAndFiveNotEightAndTwo()
    {
        var panel = new BalancedWrapPanel();
        var chips = Chips(panel, 10, 120);
        panel.Measure(new Size(1000, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, 1000, panel.DesiredSize.Height));

        // 1000 px holds 8 chips of 120, so a plain wrap gives 8 + 2; the balanced panel gives 5 + 5.
        Assert.Equal(88, panel.DesiredSize.Height);
        Assert.Equal(600, panel.DesiredSize.Width);
        Assert.Equal(0, chips[0].Bounds.Y);
        Assert.Equal(0, chips[4].Bounds.Y);
        Assert.Equal(44, chips[5].Bounds.Y);
        Assert.Equal(0, chips[5].Bounds.X);
        Assert.Equal(480, chips[4].Bounds.X);
    }

    [Fact]
    public void TheBalancedWrapPanelStaysOneRowWhenEverythingFitsAndSkipsHiddenChips()
    {
        var panel = new BalancedWrapPanel();
        var chips = Chips(panel, 4, 100);
        chips[1].IsVisible = false;
        panel.Measure(new Size(1000, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, 1000, panel.DesiredSize.Height));

        Assert.Equal(44, panel.DesiredSize.Height);
        Assert.Equal(300, panel.DesiredSize.Width);
        Assert.Equal(100, chips[0].Bounds.Right);
        Assert.Equal(100, chips[2].Bounds.X);
    }

    [Fact]
    public void TheBalancedWrapPanelKeepsTheGreedyWrapWhenAnEvenRowWouldNotFit()
    {
        var panel = new BalancedWrapPanel();
        var chips = Chips(panel, 3, 100);
        chips[2].Width = 250;
        // 260 px: 100 + 100 fits, 250 alone on the next row; an even 2 + 1 split is the same rows, so the heights agree.
        panel.Measure(new Size(260, double.PositiveInfinity));
        Assert.Equal(88, panel.DesiredSize.Height);
        Assert.True(panel.DesiredSize.Width <= 260);
    }
}
