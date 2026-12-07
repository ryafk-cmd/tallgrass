using System.Buffers.Binary;
using System.Text;
using Tallgrass.Core;
using Xunit;

namespace Tallgrass.Core.Tests;

public class ThreeDsCryptoTests
{
    [Theory]
    [InlineData(0x04, ThreeDsCryptoState.Decrypted)]
    [InlineData(0x01, ThreeDsCryptoState.FixedKey)]
    [InlineData(0x00, ThreeDsCryptoState.Encrypted)]
    [InlineData(0x20, ThreeDsCryptoState.Encrypted)]
    public void NcsdPartitionZeroFlags(byte flags7, ThreeDsCryptoState expected)
    {
        var info = ThreeDsCrypto.Inspect(Ncsd(flags7));
        Assert.Equal(expected, info.State);
        Assert.Equal("CTR-P-BNDA", info.ProductCode);
        Assert.Equal(0x0004000000164800UL, info.ProgramId);
        Assert.Equal((flags7 & 0x20) != 0, info.SeedCrypto);
    }

    [Fact]
    public void BareNcchAtOffsetZero()
    {
        var img = new byte[0x200];
        WriteNcch(img, 0, 0x04);
        Assert.Equal(ThreeDsCryptoState.Decrypted, ThreeDsCrypto.Inspect(img).State);
    }

    [Fact]
    public void TruncatedOrGarbageIsUnknown()
    {
        Assert.Equal(ThreeDsCryptoState.Unknown, ThreeDsCrypto.Inspect(Ncsd(0x04).AsSpan(0, 0x4100)).State);
        Assert.Equal(ThreeDsCryptoState.Unknown, ThreeDsCrypto.Inspect(new byte[0x5000]).State);
    }

    private static byte[] Ncsd(byte flags7)
    {
        var img = new byte[0x4200];
        Encoding.ASCII.GetBytes("NCSD").CopyTo(img, 0x100);
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(0x120), 0x20); // partition 0 at 0x20 media units = 0x4000
        WriteNcch(img, 0x4000, flags7);
        return img;
    }

    private static void WriteNcch(byte[] img, int at, byte flags7)
    {
        Encoding.ASCII.GetBytes("NCCH").CopyTo(img, at + 0x100);
        BinaryPrimitives.WriteUInt64LittleEndian(img.AsSpan(at + 0x118), 0x0004000000164800UL);
        Encoding.ASCII.GetBytes("CTR-P-BNDA").CopyTo(img, at + 0x150);
        img[at + 0x18F] = flags7;
    }
}
