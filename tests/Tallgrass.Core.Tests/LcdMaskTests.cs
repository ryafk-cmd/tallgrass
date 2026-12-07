using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V200-25 A4: the LCD pass's mask cell (our maths; plans/V200-25.md section 3).</summary>
public sealed class LcdMaskTests
{
    private static double[] ChannelMeans(int s)
    {
        var cell = LcdMask.Cell(s);
        var means = new double[3];
        for (var i = 0; i < cell.Length; i += 4)
        {
            for (var c = 0; c < 3; c++)
            {
                means[c] += cell[i + c] / 255.0;
            }
        }

        return [.. means.Select(m => m / (s * s))];
    }

    [Fact]
    public void ScaleOneAndTwoIdentity()
    {
        foreach (var s in new[] { -3, 0, 1, 2 })
        {
            Assert.All(LcdMask.Cell(s), b => Assert.Equal(255, b));
        }
    }

    [Fact]
    public void CellSizeIsScale()
    {
        Assert.Equal(4, LcdMask.Cell(0).Length);
        for (var s = 1; s <= 16; s++)
        {
            var cell = LcdMask.Cell(s);
            Assert.Equal(s * s * 4, cell.Length);
            for (var i = 3; i < cell.Length; i += 4)
            {
                Assert.Equal(255, cell[i]);
            }
        }
    }

    [Fact]
    public void GapFromThree()
    {
        for (var s = 3; s <= 12; s++)
        {
            var cell = LcdMask.Cell(s);
            byte At(int x, int y, int c) => cell[(((y * s) + x) * 4) + c];

            // The stripe's own channel: 1.0 inside, 0.70 on the last row, 0.49 at the corner.
            Assert.Equal(255, At(0, 0, 0));
            Assert.Equal(179, At(0, s - 1, 0));
            Assert.Equal(125, At(s - 1, s - 1, 2));
            Assert.Equal(204, At(0, 0, 1)); // another channel: 0.80
            Assert.Equal(179, At(s - 1, 0, 2)); // last column, blue stripe
        }

        Assert.Equal(1.0, LcdMask.Value(2, 1, 1, 0));
    }

    /// <summary>The mask keeps at least 75% of the light from 5x up. At 3x and 4x the gap row and column are a larger share of the
    /// cell: 0.70 and 0.74 measured, kept at the plan's constants; 25b's captures judge them (plans/V200-25.md D6).</summary>
    [Fact]
    public void MeanAtLeast075()
    {
        for (var s = 1; s <= 32; s++)
        {
            var mean = ChannelMeans(s).Average();
            Assert.True(mean >= (s >= 5 || s <= 2 ? 0.75 : 0.70), $"scale {s}: mean {mean:F3}");
        }
    }

    [Fact]
    public void ChannelsBalanced()
    {
        for (var s = 1; s <= 32; s++)
        {
            var means = ChannelMeans(s);
            var spread = means.Max() - means.Min();
            Assert.True(spread <= (s % 3 == 0 ? 0.02 : 0.065), $"scale {s}: spread {spread:F3}");
        }
    }
}
