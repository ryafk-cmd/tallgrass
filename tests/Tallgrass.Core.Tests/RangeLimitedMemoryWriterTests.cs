using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>Task V19-6 (L4): comfort writes reach only GBA work RAM.</summary>
public class RangeLimitedMemoryWriterTests
{
    private sealed class Recorder : IGameMemoryWriter
    {
        public readonly List<uint> Writes = [];

        public bool TryWrite(uint address, ReadOnlySpan<byte> source)
        {
            Writes.Add(address);
            return true;
        }
    }

    [Theory]
    [InlineData(0x02000000u, 4, true)]
    [InlineData(0x0203FFFCu, 4, true)]
    [InlineData(0x0203FFFDu, 4, false)] // runs past the end of EWRAM
    [InlineData(0x03000000u, 1, true)]
    [InlineData(0x03007FFFu, 1, true)]
    [InlineData(0x03008000u, 1, false)]
    [InlineData(0x0E000000u, 1, false)] // cartridge save memory
    [InlineData(0x08000000u, 1, false)] // ROM
    [InlineData(0xFFFFFFFFu, 4, false)] // wraps around 32 bits
    public void OnlyWorkRamIsWritable(uint address, int length, bool expected)
    {
        var inner = new Recorder();
        var writer = new RangeLimitedMemoryWriter(inner, RangeLimitedMemoryWriter.GbaWorkRam);

        Assert.Equal(expected, writer.TryWrite(address, new byte[length]));
        Assert.Equal(expected ? 1 : 0, inner.Writes.Count);
    }
}
