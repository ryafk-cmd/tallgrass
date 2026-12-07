using Avalonia;
using Avalonia.Controls;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task LF2-2: the Settings page's two-column flow. Runs on the shared headless session.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class FlowColumnsPanelTests : HeadlessTestBase
{
    [Theory]
    [InlineData(600, 1)]
    [InlineData(863, 1)]
    [InlineData(864, 2)]
    [InlineData(1200, 2)]
    public void TheFlowPanelShowsTwoColumnsOnlyOnceItIsWideEnough(double width, int columns)
    {
        Assert.Equal(columns, FlowColumnsPanel.ColumnsFor(width));
    }

    [Theory]
    [InlineData(1000, 1)]
    [InlineData(1119, 1)]
    [InlineData(1120, 2)]
    [InlineData(1200, 2)]
    [InlineData(1328, 2)]
    public void TheFormPagesStayOneColumnUnderTheirOwnMinimum(double width, int columns)
    {
        // V123-5b: Transfer, Event gallery, Trainer card and Team builder use FormTwoColumnMin; a "pagecard" is a column item.
        Assert.Equal(columns, FlowColumnsPanel.ColumnsFor(width, FlowColumnsPanel.FormTwoColumnMin));
        var card = new Border();
        card.Classes.Add("pagecard");
        Assert.True(FlowColumnsPanel.IsColumnItem(card, flowPageCards: true));
    }

    [Fact]
    public void APageCardIsAColumnItemOnlyWhereThePanelFlowsPageCards()
    {
        // V124-1: Settings and the game page keep a stray PageCard full width; only the form pages flow them.
        var card = new Border { Height = 40 };
        card.Classes.Add("pagecard");
        Assert.False(FlowColumnsPanel.IsColumnItem(card));
        Assert.False(FlowColumnsPanel.IsColumnItem(card, flowPageCards: false));
        foreach (var (flow, width) in new[] { (false, 1000.0), (true, (1000 - FlowColumnsPanel.ColumnGap) / 2) })
        {
            var panel = new FlowColumnsPanel { Spacing = 10, FlowPageCards = flow };
            var a = new Border { Height = 40 };
            var b = new Border { Height = 40 };
            a.Classes.Add("pagecard");
            b.Classes.Add("pagecard");
            panel.Children.Add(a);
            panel.Children.Add(b);
            panel.Measure(new Size(1000, double.PositiveInfinity));
            panel.Arrange(new Rect(0, 0, 1000, panel.DesiredSize.Height));
            Assert.Equal(width, a.Bounds.Width, 0.01);
        }
    }

    [Theory]
    [InlineData(100, 400, 116)]   // fits: itself plus the ring
    [InlineData(1000, 400, 400)]  // taller than the viewport: its top, viewport tall
    [InlineData(100, 0, 116)]     // no scroll viewer above: unchanged
    public void FocusRevealRectNeverAsksForMoreThanTheViewport(double controlHeight, double viewportHeight, double expected)
    {
        var rect = MainWindow.FocusRevealRect(new Size(200, controlHeight), viewportHeight);
        Assert.Equal((-8.0, -8.0, 216.0, expected), (rect.X, rect.Y, rect.Width, rect.Height));
    }

    private static Border FlowCard(double height, bool card)
    {
        var b = new Border { MinHeight = height }; // not Height: a card stretches into its slot (V132-5b), a fixed height would centre in it
        if (card) b.Classes.Add("settingcard");
        return b;
    }

    private static (FlowColumnsPanel Panel, List<Border> Items) FlowPanelAt(double width, params (double Height, bool Card)[] items)
    {
        var panel = new FlowColumnsPanel { Spacing = 10 };
        var list = items.Select(i => FlowCard(i.Height, i.Card)).ToList();
        foreach (var b in list) panel.Children.Add(b);
        panel.Measure(new Size(width, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, width, panel.DesiredSize.Height));
        return (panel, list);
    }

    [Fact]
    public void TheFlowPanelStartsBothColumnsLevelAndHonoursMaxColumns()
    {
        // LF2-5 step c: with no heading first, the right column used to start one spacing lower than the left.
        var (panel, items) = FlowPanelAt(1000, (50, true), (30, true), (40, true));
        Assert.Equal(0, items[0].Bounds.Y);
        Assert.Equal(0, items[1].Bounds.Y);
        Assert.Equal(60, items[2].Bounds.Y); // V132-5b: the opening pair (50 and 30, 20 apart) ends level at 50, so the next card sits at 50 + 10
        Assert.Equal(100, panel.DesiredSize.Height);

        // A pair more than 48 px apart keeps its stagger: the shorter column is not padded out.
        var (_, far) = FlowPanelAt(1000, (100, true), (30, true), (40, true));
        Assert.Equal(40, far[2].Bounds.Y);

        var single = new FlowColumnsPanel { Spacing = 10, MaxColumns = 1 };
        var game = new Border { Height = 50 };
        game.Classes.Add("gamesection");
        var game2 = new Border { Height = 30 };
        game2.Classes.Add("gamesection");
        single.Children.Add(game);
        single.Children.Add(game2);
        single.Measure(new Size(1000, double.PositiveInfinity));
        single.Arrange(new Rect(0, 0, 1000, single.DesiredSize.Height));
        Assert.Equal((0, 60, 1000), (game2.Bounds.X, game2.Bounds.Y, game2.Bounds.Width)); // stacked full width under MaxColumns = 1
    }

    [Fact]
    public void AWideGameSectionSpansBothColumnsBelowThePair()
    {
        // V173-3: the Pokémon reference card ("widesection") left one column empty for most of its height at 1280.
        var panel = new FlowColumnsPanel { Spacing = 10, MaxColumns = 2 };
        Border[] sections = [new Border { Height = 50 }, new Border { Height = 30 }, new Border { Height = 400 }];
        foreach (var s in sections)
        {
            s.Classes.Add("gamesection");
            s.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top; // the 30 card is not centred in the pair's 50 slot
            panel.Children.Add(s);
        }

        sections[2].Classes.Add("widesection");
        panel.Measure(new Size(1000, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, 1000, panel.DesiredSize.Height));
        Assert.Equal(sections[0].Bounds.Y, sections[1].Bounds.Y); // the pair still sits side by side
        Assert.NotEqual(sections[0].Bounds.X, sections[1].Bounds.X);
        Assert.Equal((0, 60, 1000), (sections[2].Bounds.X, sections[2].Bounds.Y, sections[2].Bounds.Width));
    }

    [Fact]
    public void TheFlowPanelIsOneStackUnderTheBreakpoint()
    {
        var (panel, items) = FlowPanelAt(800, (50, true), (30, true), (40, true));
        Assert.All(items, b => Assert.Equal(0, b.Bounds.X));
        Assert.All(items, b => Assert.Equal(800, b.Bounds.Width));
        Assert.Equal(0, items[0].Bounds.Y);
        Assert.Equal(60, items[1].Bounds.Y);
        Assert.Equal(100, items[2].Bounds.Y);
        Assert.Equal(140, panel.DesiredSize.Height);
    }

    [Fact]
    public void TheFlowPanelPutsEachCardInTheShorterColumnAndLetsOtherChildrenSpan()
    {
        // heading (full width), then cards 100, 40, 40, 40 (the 40s all go to the right column), then a full-width note.
        var (panel, items) = FlowPanelAt(1000, (20, false), (100, true), (40, true), (40, true), (40, true), (25, false));
        var colWidth = (1000 - FlowColumnsPanel.ColumnGap) / 2;
        Assert.Equal(1000, items[0].Bounds.Width);
        Assert.Equal(0, items[1].Bounds.X);
        Assert.Equal(colWidth, items[1].Bounds.Width, 0.01);
        Assert.Equal(colWidth + FlowColumnsPanel.ColumnGap, items[2].Bounds.X, 0.01);
        Assert.Equal(items[1].Bounds.Y, items[2].Bounds.Y);   // the second card starts level with the first
        Assert.Equal(colWidth + FlowColumnsPanel.ColumnGap, items[3].Bounds.X, 0.01);
        Assert.Equal(items[2].Bounds.Bottom + 10, items[3].Bounds.Y, 0.01);
        Assert.Equal(colWidth + FlowColumnsPanel.ColumnGap, items[4].Bounds.X, 0.01);
        // the left column ends at 30 + 100 = 130 (heading 20 + 10 gap), the right at 30 + 40 * 3 + 20 = 170: the note sits below the taller one.
        Assert.Equal(0, items[5].Bounds.X);
        Assert.Equal(1000, items[5].Bounds.Width);
        Assert.Equal(items[4].Bounds.Bottom + 10, items[5].Bounds.Y, 0.01);
        Assert.Equal(items[5].Bounds.Bottom, panel.DesiredSize.Height, 0.01);
    }

    [Fact]
    public void TheFlowPanelLetsAGroupWithOneCardSpanTheWidth()
    {
        // heading, one card, heading, two cards: the lone card spans, the pair shares the band.
        var (_, items) = FlowPanelAt(1000, (20, false), (40, true), (20, false), (40, true), (40, true));
        Assert.Equal(1000, items[1].Bounds.Width);
        Assert.Equal(0, items[1].Bounds.X);
        Assert.Equal((1000 - FlowColumnsPanel.ColumnGap) / 2, items[3].Bounds.Width, 0.01);
        Assert.True(items[4].Bounds.X > 0);
        Assert.Equal(items[3].Bounds.Y, items[4].Bounds.Y);
    }

    [Fact]
    public void TheFlowPanelSkipsHiddenChildren()
    {
        var panel = new FlowColumnsPanel { Spacing = 10 };
        var hidden = FlowCard(50, true);
        hidden.IsVisible = false;
        var shown = FlowCard(30, true);
        panel.Children.Add(hidden);
        panel.Children.Add(shown);
        panel.Measure(new Size(1000, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, 1000, panel.DesiredSize.Height));
        Assert.Equal(0, shown.Bounds.Y);
        Assert.Equal(30, panel.DesiredSize.Height);
    }
}
