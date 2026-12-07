using Avalonia;
using Avalonia.Input;
using Xunit;

namespace Tallgrass.App.Tests;

/// <summary>Task V17-8b L6: the arrow keys between cover cards (pure geometry, no window needed).</summary>
public sealed class CoverGridNavigationTests
{
    // three cards in the first row, two in the second (reading order, 160 x 214 cards)
    private static readonly IReadOnlyList<Rect> Cards =
    [
        new(0, 0, 160, 214), new(174, 0, 160, 214), new(348, 0, 160, 214),
        new(0, 228, 160, 214), new(174, 228, 160, 214),
    ];

    [Theory]
    [InlineData(0, Key.Right, 1)]
    [InlineData(4, Key.Right, -1)]
    [InlineData(0, Key.Left, -1)]
    [InlineData(3, Key.Left, 2)]
    [InlineData(1, Key.Down, 4)]
    [InlineData(2, Key.Down, 4)]
    [InlineData(0, Key.Down, 3)]
    [InlineData(3, Key.Down, -1)]
    [InlineData(4, Key.Up, 1)]
    [InlineData(3, Key.Up, 0)]
    [InlineData(1, Key.Up, -1)]
    public void ArrowKeysMoveToTheNeighbourOrStay(int from, Key key, int expected) =>
        Assert.Equal(expected, CoverGridNavigation.Neighbour(Cards, from, key));
}
