using Xunit;

namespace Tallgrass.Core.Tests;

public class AudioRingBufferTests
{
    [Fact]
    public void ReadReturnsExactlyWhatWasWrittenInOrder()
    {
        var buffer = new AudioRingBuffer(capacityFrames: 8);
        buffer.Write([1, -1, 2, -2, 3, -3]); // 3 stereo frames

        var dest = new short[6];
        var read = buffer.Read(dest);

        Assert.Equal(3, read);
        Assert.Equal(new short[] { 1, -1, 2, -2, 3, -3 }, dest);
        Assert.Equal(0, buffer.AvailableFrames);
    }

    [Fact]
    public void AvailableFramesTracksWhatHasNotBeenReadYet()
    {
        var buffer = new AudioRingBuffer(4);
        buffer.Write([1, 1, 2, 2]);

        Assert.Equal(2, buffer.AvailableFrames);
    }

    [Fact]
    public void WritingPastCapacityOverwritesTheOldestFramesAndCountsAnOverrun()
    {
        var buffer = new AudioRingBuffer(2);
        buffer.Write([1, 1, 2, 2, 3, 3]); // 3 frames into a 2-frame buffer

        Assert.Equal(2, buffer.AvailableFrames);
        Assert.Equal(1, buffer.OverrunFrames);

        var dest = new short[4];
        buffer.Read(dest);
        Assert.Equal(new short[] { 2, 2, 3, 3 }, dest); // frame 1 was dropped, not frame 2 or 3
    }

    [Fact]
    public void ReadingMoreThanAvailablePadsWithSilenceAndCountsAnUnderrun()
    {
        var buffer = new AudioRingBuffer(8);
        buffer.Write([5, 5]);

        var dest = new short[6]; // asking for 3 frames, only 1 is available
        var read = buffer.Read(dest);

        Assert.Equal(1, read);
        Assert.Equal(new short[] { 5, 5, 0, 0, 0, 0 }, dest);
        Assert.Equal(2, buffer.UnderrunFrames);
    }

    [Fact]
    public void WrapsAroundCorrectlyAcrossMultipleWriteReadCycles()
    {
        var buffer = new AudioRingBuffer(3);
        for (var cycle = 0; cycle < 5; cycle++)
        {
            buffer.Write([(short)cycle, (short)-cycle, (short)(cycle + 1), (short)-(cycle + 1)]);
            var dest = new short[4];
            buffer.Read(dest);
            Assert.Equal(new short[] { (short)cycle, (short)-cycle, (short)(cycle + 1), (short)-(cycle + 1) }, dest);
        }

        Assert.Equal(0, buffer.AvailableFrames);
    }

    [Fact]
    public void RejectsOddLengthWrites()
    {
        var buffer = new AudioRingBuffer(4);

        Assert.Throws<ArgumentException>(() => buffer.Write([1, 2, 3]));
    }

    [Fact]
    public void RejectsNonPositiveCapacity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AudioRingBuffer(0));
    }
}
