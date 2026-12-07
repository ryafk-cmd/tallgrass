using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

public sealed class RomPatcherTests
{
    private static readonly byte[] Source = Enumerable.Range(0, 64).Select(i => (byte)(i * 3)).ToArray();

    [Fact]
    public void DetectsEachFormatAndRejectsOthers()
    {
        Assert.Equal(PatchFormat.Ips, RomPatcher.Detect("PATCHEOF"u8));
        Assert.Equal(PatchFormat.Ups, RomPatcher.Detect("UPS1...."u8));
        Assert.Equal(PatchFormat.Bps, RomPatcher.Detect("BPS1...."u8));
        Assert.Null(RomPatcher.Detect("MZ\x90\x00"u8));
        Assert.Throws<PatchException>(() => RomPatcher.Apply("nope"u8, Source));
    }

    [Fact]
    public void IpsAppliesNormalAndRleRecords()
    {
        var ips = new List<byte>();
        ips.AddRange("PATCH"u8.ToArray());
        ips.AddRange([0x00, 0x00, 0x02, 0x00, 0x03, 0xAA, 0xBB, 0xCC]); // 3 bytes at offset 2
        ips.AddRange([0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x04, 0xEE]); // RLE: 4 x 0xEE at offset 0x10
        ips.AddRange("EOF"u8.ToArray());

        var result = RomPatcher.Apply(ips.ToArray(), Source);

        Assert.Equal(Source.Length, result.Length);
        Assert.Equal(new byte[] { 0xAA, 0xBB, 0xCC }, result[2..5]);
        Assert.Equal(new byte[] { 0xEE, 0xEE, 0xEE, 0xEE }, result[0x10..0x14]);
        Assert.Equal(Source[0], result[0]);
        Assert.Equal(Source[5], result[5]);
        Assert.Equal(Source[0x14], result[0x14]);
    }

    [Fact]
    public void IpsGrowsPastTheEndAndZeroFillsTheGap()
    {
        var ips = new List<byte>();
        ips.AddRange("PATCH"u8.ToArray());
        ips.AddRange([0x00, 0x00, 0x48, 0x00, 0x02, 0x11, 0x22]); // offset 72: 8 bytes beyond the 64-byte source
        ips.AddRange("EOF"u8.ToArray());

        var result = RomPatcher.Apply(ips.ToArray(), Source);

        Assert.Equal(74, result.Length);
        Assert.All(result[64..72], b => Assert.Equal(0, b));
        Assert.Equal(new byte[] { 0x11, 0x22 }, result[72..]);
    }

    [Fact]
    public void IpsTruncateLengthAfterEofShrinksTheResult()
    {
        var ips = new List<byte>();
        ips.AddRange("PATCH"u8.ToArray());
        ips.AddRange([0x00, 0x00, 0x00, 0x00, 0x01, 0x7F]);
        ips.AddRange("EOF"u8.ToArray());
        ips.AddRange([0x00, 0x00, 0x20]);

        var result = RomPatcher.Apply(ips.ToArray(), Source);

        Assert.Equal(0x20, result.Length);
        Assert.Equal(0x7F, result[0]);
    }

    [Fact]
    public void IpsWithoutEofMarkerIsRefused()
    {
        var ips = new List<byte>();
        ips.AddRange("PATCH"u8.ToArray());
        ips.AddRange([0x00, 0x00, 0x00, 0x00, 0x01, 0x7F]);

        Assert.Throws<PatchException>(() => RomPatcher.Apply(ips.ToArray(), Source));
    }

    [Fact]
    public void UpsTurnsSourceIntoTargetAndChecksBothCrcs()
    {
        var target = (byte[])Source.Clone();
        target[5] ^= 0xFF;
        target[6] ^= 0x0F;
        target[40] ^= 0x01;
        var patch = BuildUps(Source, target);

        Assert.Equal(target, RomPatcher.Apply(patch, Source));

        var info = RomPatcher.Inspect(patch);
        Assert.Equal(PatchFormat.Ups, info.Format);
        Assert.Equal(64, info.SourceSize);
        Assert.Equal(RomHashes.Crc32(Source), info.SourceCrc32);
        Assert.Equal(RomHashes.Crc32(target), info.TargetCrc32);
    }

    [Fact]
    public void UpsCanGrowTheRom()
    {
        var target = Source.Concat(new byte[] { 9, 8, 7, 6 }).ToArray();
        var patch = BuildUps(Source, target);

        Assert.Equal(target, RomPatcher.Apply(patch, Source));
    }

    [Fact]
    public void UpsRefusesAWrongBaseAndACorruptPatch()
    {
        var target = (byte[])Source.Clone();
        target[5] ^= 0xFF;
        var patch = BuildUps(Source, target);

        var wrongBase = (byte[])Source.Clone();
        wrongBase[0] ^= 1;
        var wrong = Assert.Throws<PatchException>(() => RomPatcher.Apply(patch, wrongBase));
        Assert.Contains("Wrong base", wrong.Message, StringComparison.Ordinal);

        var corrupt = (byte[])patch.Clone();
        corrupt[8] ^= 0x55;
        var bad = Assert.Throws<PatchException>(() => RomPatcher.Apply(corrupt, Source));
        Assert.Contains("corrupt", bad.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BpsAppliesAllFourActions()
    {
        // Target = source[0..8] (SourceRead) + "HI!!" (TargetRead) + source[20..24] (SourceCopy)
        //        + "HI!!" again via TargetCopy of the 4 bytes written after the first 8.
        var target = new List<byte>();
        target.AddRange(Source[..8]);
        target.AddRange("HI!!"u8.ToArray());
        target.AddRange(Source[20..24]);
        target.AddRange("HI!!"u8.ToArray());

        var body = new List<byte>();
        AddVarint(body, ((8UL - 1) << 2) | 0); // SourceRead 8
        AddVarint(body, ((4UL - 1) << 2) | 1); // TargetRead 4
        body.AddRange("HI!!"u8.ToArray());
        AddVarint(body, ((4UL - 1) << 2) | 2); // SourceCopy 4
        AddVarint(body, 20UL << 1); // +20 from 0
        AddVarint(body, ((4UL - 1) << 2) | 3); // TargetCopy 4
        AddVarint(body, 8UL << 1); // +8 from 0 (where "HI!!" starts)

        var patch = BuildBps(Source, target.ToArray(), body);

        var result = RomPatcher.Apply(patch, Source);

        Assert.Equal(target.ToArray(), result);
    }

    [Fact]
    public void BpsSourceCopyMovesBackwardsWithTheSignBit()
    {
        var target = new List<byte>();
        target.AddRange(Source[30..34]);
        target.AddRange(Source[10..14]);

        var body = new List<byte>();
        AddVarint(body, ((4UL - 1) << 2) | 2);
        AddVarint(body, 30UL << 1); // +30
        AddVarint(body, ((4UL - 1) << 2) | 2);
        AddVarint(body, (24UL << 1) | 1); // sourceRel is 34 after the first copy; -24 -> 10

        var patch = BuildBps(Source, target.ToArray(), body);

        Assert.Equal(target.ToArray(), RomPatcher.Apply(patch, Source));
    }

    [Fact]
    public void BpsRefusesWrongBaseCorruptPatchAndBadResult()
    {
        var target = Source.ToArray();
        var body = new List<byte>();
        AddVarint(body, ((64UL - 1) << 2) | 0);
        var patch = BuildBps(Source, target, body);
        Assert.Equal(target, RomPatcher.Apply(patch, Source));

        var wrongBase = (byte[])Source.Clone();
        wrongBase[63] ^= 0xFF;
        Assert.Throws<PatchException>(() => RomPatcher.Apply(patch, wrongBase));

        var corrupt = (byte[])patch.Clone();
        corrupt[6] ^= 0x01;
        Assert.Throws<PatchException>(() => RomPatcher.Apply(corrupt, Source));

        // A patch whose actions do not reproduce the CRC it promises must fail its target check.
        var lyingTarget = (byte[])target.Clone();
        lyingTarget[0] ^= 0xFF;
        var lying = BuildBps(Source, lyingTarget, body);
        var ex = Assert.Throws<PatchException>(() => RomPatcher.Apply(lying, Source));
        Assert.Contains("failed its check", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SkipBaseChecksAppliesUpsAndBpsToAWrongBaseButStillRefusesACorruptPatch()
    {
        // Task V183-2: "Apply anyway" skips the source and target CRCs only.
        var wrongBase = (byte[])Source.Clone();
        wrongBase[40] ^= 0xFF;

        var upsTarget = (byte[])Source.Clone();
        upsTarget[5] ^= 0xFF;
        var ups = BuildUps(Source, upsTarget);
        Assert.Throws<PatchException>(() => RomPatcher.Apply(ups, wrongBase));
        var upsOut = RomPatcher.Apply(ups, wrongBase, skipBaseChecks: true);
        Assert.Equal(upsTarget[5], upsOut[5]);
        Assert.Equal(wrongBase[40], upsOut[40]);

        var body = new List<byte>();
        AddVarint(body, ((64UL - 1) << 2) | 0);
        var bps = BuildBps(Source, Source, body);
        Assert.Throws<PatchException>(() => RomPatcher.Apply(bps, wrongBase));
        Assert.Equal(wrongBase, RomPatcher.Apply(bps, wrongBase, skipBaseChecks: true));

        var corrupt = (byte[])bps.Clone();
        corrupt[6] ^= 0x01;
        var ex = Assert.Throws<PatchException>(() => RomPatcher.Apply(corrupt, Source, skipBaseChecks: true));
        Assert.Contains("corrupt", ex.Message, StringComparison.Ordinal);
        var corruptUps = (byte[])ups.Clone();
        corruptUps[8] ^= 0x55;
        Assert.Throws<PatchException>(() => RomPatcher.Apply(corruptUps, wrongBase, skipBaseChecks: true));
    }

    [Fact]
    public void TruncatedPatchesFailCleanlyNotWithARawException()
    {
        var target = (byte[])Source.Clone();
        target[5] ^= 0xFF;
        var patch = BuildUps(Source, target);

        Assert.Throws<PatchException>(() => RomPatcher.Apply(patch.AsSpan(0, patch.Length - 5), Source));
        Assert.Throws<PatchException>(() => RomPatcher.Apply("UPS1"u8, Source));
    }

    [Fact]
    public void HashesMatchKnownVectors()
    {
        var data = Encoding.ASCII.GetBytes("123456789");

        Assert.Equal("CBF43926", RomHashes.Crc32Hex(data));
        Assert.Equal("F7C3BC1D808E04732ADF679965CCC34CA7AE3441", RomHashes.Sha1Hex(data));
    }

    [Fact]
    public void IpsRleWorkCapRefusesExcessiveWrites()
    {
        var patch = new List<byte>();
        patch.AddRange("PATCH"u8.ToArray());
        // Each RLE record writes 65535 bytes at offset 0; 1025 records exceed MaxIpsWork (64 MB).
        var records = (int)(RomPatcher.MaxIpsWork / 65535) + 2;
        for (var i = 0; i < records; i++)
        {
            patch.AddRange([0, 0, 0, 0, 0, 0xFF, 0xFF, 0xAA]);
        }

        patch.AddRange("EOF"u8.ToArray());
        Assert.Throws<PatchException>(() => RomPatcher.Apply(patch.ToArray(), Source));
    }

    [Fact]
    public void BpsLengthOverflowAndTargetReadIntoFooterAreRefused()
    {
        // (data >> 2) == int.MaxValue -> checked((int)(data >> 2) + 1) must throw PatchException, not wrap negative.
        var overflowBody = new List<byte>();
        AddVarint(overflowBody, ((ulong)int.MaxValue << 2) | 0);
        var overflowBps = BuildBps(Source, Source, overflowBody);
        Assert.Throws<PatchException>(() => RomPatcher.Apply(overflowBps, Source, skipBaseChecks: true));

        // TargetRead claiming 16 bytes when only 4 bytes exist before the 12-byte footer must not read into the footer.
        var footerReadBody = new List<byte>();
        AddVarint(footerReadBody, ((16UL - 1) << 2) | 1);
        footerReadBody.AddRange([1, 2, 3, 4]);
        var footerReadBps = BuildBps(Source, Source, footerReadBody);
        Assert.Throws<PatchException>(() => RomPatcher.Apply(footerReadBps, Source, skipBaseChecks: true));
    }

    private static void AddVarint(List<byte> to, ulong value)
    {
        while (true)
        {
            var x = (byte)(value & 0x7F);
            value >>= 7;
            if (value == 0)
            {
                to.Add((byte)(0x80 | x));
                return;
            }

            to.Add(x);
            value--;
        }
    }

    private static byte[] Footer(List<byte> patch, byte[] source, byte[] target)
    {
        var tail = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(tail, RomHashes.Crc32(source));
        BinaryPrimitives.WriteUInt32LittleEndian(tail.AsSpan(4), RomHashes.Crc32(target));
        patch.AddRange(tail.AsSpan(0, 8).ToArray());
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(crc, RomHashes.Crc32(patch.ToArray()));
        patch.AddRange(crc);
        return patch.ToArray();
    }

    private static byte[] BuildBps(byte[] source, byte[] target, List<byte> body)
    {
        var patch = new List<byte>();
        patch.AddRange("BPS1"u8.ToArray());
        AddVarint(patch, (ulong)source.Length);
        AddVarint(patch, (ulong)target.Length);
        AddVarint(patch, 0);
        patch.AddRange(body);
        return Footer(patch, source, target);
    }

    private static byte[] BuildUps(byte[] source, byte[] target)
    {
        var patch = new List<byte>();
        patch.AddRange("UPS1"u8.ToArray());
        AddVarint(patch, (ulong)source.Length);
        AddVarint(patch, (ulong)target.Length);
        var size = Math.Max(source.Length, target.Length);
        var pos = 0;
        var last = 0;
        while (pos < size)
        {
            byte S(int i) => i < source.Length ? source[i] : (byte)0;
            byte T(int i) => i < target.Length ? target[i] : (byte)0;
            if (S(pos) == T(pos))
            {
                pos++;
                continue;
            }

            AddVarint(patch, (ulong)(pos - last));
            while (pos < size && S(pos) != T(pos))
            {
                patch.Add((byte)(S(pos) ^ T(pos)));
                pos++;
            }

            patch.Add(0);
            pos++;
            last = pos;
        }

        return Footer(patch, source, target);
    }
}
