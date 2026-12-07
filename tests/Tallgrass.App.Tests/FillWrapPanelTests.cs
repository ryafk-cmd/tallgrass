using Avalonia;
using Avalonia.Controls;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>V150-RL: FillWrapPanel stretches its last child to the line end and shrinks a child wider than the row.
/// V200-7: runs on the shared headless session. Avalonia controls bind Dispatcher.UIThread to the thread that first makes one,
/// so building them on a plain xUnit thread could take that binding before the session did (a rare "different thread owns it" failure in the first window test).</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed class FillWrapPanelTests : HeadlessTestBase
{
    // The width comes from the content, not from Width, so the panel (not the control) decides the arranged width.
    private static Border Box(double width) => new() { Child = new Canvas { Width = width, Height = 20 } };

    [Fact]
    public async Task TheLastChildFillsTheRestOfItsLine()
    {
        await Session.Dispatch(() =>
        {
            var first = Box(100);
            var last = Box(100);
            var panel = new FillWrapPanel { Children = { first, last } };

            panel.Measure(new Size(400, double.PositiveInfinity));
            panel.Arrange(new Rect(0, 0, 400, 20));

            Assert.Equal(100, first.Bounds.Width);
            Assert.Equal(284, last.Bounds.Width);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AChildWiderThanTheRowShrinksInsteadOfOverflowing()
    {
        await Session.Dispatch(() =>
        {
            var wide = Box(500);
            var panel = new FillWrapPanel { Children = { wide } };

            panel.Measure(new Size(300, double.PositiveInfinity));
            panel.Arrange(new Rect(0, 0, 300, 20));

            Assert.Equal(300, wide.Bounds.Width);
        }, CancellationToken.None);
    }
}
