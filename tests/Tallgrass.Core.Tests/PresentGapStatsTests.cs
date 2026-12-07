using Xunit;

namespace Tallgrass.Core.Tests;

public class PresentGapStatsTests
{
    [Fact]
    public void EmptySetGivesZeroEverywhere()
    {
        var stats = new PresentGapStats();
        Assert.Equal(0, stats.Count);
        Assert.Equal(0, stats.P50);
        Assert.Equal(0, stats.P95);
        Assert.Equal(0, stats.P99);
        Assert.Equal(0, stats.WorstMs);
        Assert.Equal(0, stats.GapsOver25Ms);
        Assert.Equal(0, stats.DroppedPercent);
    }

    [Fact]
    public void OneSampleIsEveryPercentile()
    {
        var stats = new PresentGapStats();
        stats.Add(16.7);
        Assert.Equal(1, stats.Count);
        Assert.Equal(16.7, stats.P50);
        Assert.Equal(16.7, stats.P95);
        Assert.Equal(16.7, stats.P99);
        Assert.Equal(16.7, stats.WorstMs);
    }

    [Fact]
    public void NearestRankOnOneToHundred()
    {
        // Gaps 1..100 ms added out of order: Pn is the value at rank ceil(n/100*100) = n.
        var stats = new PresentGapStats();
        for (var i = 100; i >= 1; i--)
        {
            stats.Add(i);
        }

        Assert.Equal(50, stats.P50);
        Assert.Equal(95, stats.P95);
        Assert.Equal(99, stats.P99);
        Assert.Equal(100, stats.Percentile(100));
        Assert.Equal(100, stats.WorstMs);
        Assert.Equal(75, stats.GapsOver25Ms);
    }

    [Fact]
    public void NearestRankRoundsTheRankUp()
    {
        // 10 gaps: P50 rank ceil(5) = 5 -> 5th smallest; P95 rank ceil(9.5) = 10 -> largest; P99 rank ceil(9.9) = 10.
        var stats = new PresentGapStats();
        foreach (var g in new[] { 16.0, 17, 16.5, 40, 16.6, 16.7, 16.8, 18, 16.9, 25 })
        {
            stats.Add(g);
        }

        Assert.Equal(16.8, stats.P50);
        Assert.Equal(40, stats.P95);
        Assert.Equal(40, stats.P99);
        Assert.Equal(1, stats.GapsOver25Ms); // 25 itself is not over 25
    }

    [Fact]
    public void AddingAfterAPercentileReadStillSorts()
    {
        var stats = new PresentGapStats();
        stats.Add(10);
        stats.Add(30);
        Assert.Equal(10, stats.P50);
        stats.Add(1);
        stats.Add(2);
        Assert.Equal(2, stats.P50);
        Assert.Equal(30, stats.P99);
    }

    [Fact]
    public void DroppedPercentUsesPacerTicks()
    {
        var stats = new PresentGapStats();
        for (var i = 0; i < 97; i++)
        {
            stats.AddFrames(1);
        }

        stats.AddFrames(3); // 2 dropped
        Assert.Equal(100, stats.Frames);
        Assert.Equal(2, stats.DroppedFrames);
        Assert.Equal(2.0, stats.DroppedPercent, 10);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void RejectsBadGaps(double gap)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PresentGapStats().Add(gap));
    }

    [Fact]
    public void RejectsBadPercentAndTicks()
    {
        var stats = new PresentGapStats();
        Assert.Throws<ArgumentOutOfRangeException>(() => stats.Percentile(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => stats.Percentile(100.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => stats.AddFrames(0));
    }
}
