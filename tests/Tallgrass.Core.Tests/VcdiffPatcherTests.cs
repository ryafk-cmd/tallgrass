using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V183-4 test-side VCDIFF writer: windows built from named instructions, raw code-table bytes and raw address
/// bytes (so the decoder's address cache is checked against hand-worked values, not against a copy of its own logic).</summary>
internal static class VcdiffTestEncoder
{
    public sealed class Win(byte[] expected)
    {
        public byte Indicator { get; set; }

        public long SrcLen { get; set; }

        public long SrcPos { get; set; }

        public long TargetLen { get; set; } = expected.Length;

        public bool WithAdler { get; set; }

        public uint? AdlerOverride { get; set; }

        public byte DeltaIndicator { get; set; }

        public byte[] Expected { get; } = expected;

        public List<byte> Data { get; } = [];

        public List<byte> Inst { get; } = [];

        public List<byte> Addr { get; } = [];

        public Win FromSource(long pos, long len)
        {
            Indicator = 1;
            SrcPos = pos;
            SrcLen = len;
            return this;
        }

        public Win FromTarget(long pos, long len)
        {
            Indicator = 2;
            SrcPos = pos;
            SrcLen = len;
            return this;
        }

        public Win Adler()
        {
            WithAdler = true;
            return this;
        }

        /// <summary>ADD with the size in the instruction stream (code 1).</summary>
        public Win Add(byte[] bytes)
        {
            Inst.Add(1);
            Var(Inst, bytes.Length);
            Data.AddRange(bytes);
            return this;
        }

        /// <summary>RUN (code 0).</summary>
        public Win Run(byte value, int count)
        {
            Inst.Add(0);
            Var(Inst, count);
            Data.Add(value);
            return this;
        }

        /// <summary>COPY of <paramref name="mode"/> with the size in the instruction stream (code 19 + 16 * mode).</summary>
        public Win Copy(int mode, int size, params byte[] addressBytes)
        {
            Inst.Add((byte)(19 + (16 * mode)));
            Var(Inst, size);
            Addr.AddRange(addressBytes);
            return this;
        }

        /// <summary>One code-table byte, then the data and address bytes it will read.</summary>
        public Win Raw(byte code, byte[]? data = null, byte[]? addr = null)
        {
            Inst.Add(code);
            Data.AddRange(data ?? []);
            Addr.AddRange(addr ?? []);
            return this;
        }
    }

    public static byte[] Var(long value)
    {
        var l = new List<byte>();
        Var(l, value);
        return [.. l];
    }

    public static void Var(List<byte> to, long value)
    {
        var parts = new List<byte> { (byte)(value & 0x7F) };
        for (value >>= 7; value > 0; value >>= 7)
        {
            parts.Add((byte)((value & 0x7F) | 0x80));
        }

        parts.Reverse();
        to.AddRange(parts);
    }

    public static uint Adler(byte[] data)
    {
        uint a = 1, b = 0;
        foreach (var x in data)
        {
            a = (a + x) % 65521;
            b = (b + a) % 65521;
        }

        return (b << 16) | a;
    }

    public static byte[] Build(Win[] windows, byte hdr = 0, byte[]? afterHdr = null)
    {
        var o = new List<byte> { 0xD6, 0xC3, 0xC4, 0x00, hdr };
        o.AddRange(afterHdr ?? []);
        foreach (var w in windows)
        {
            o.Add((byte)(w.Indicator | (w.WithAdler ? 4 : 0)));
            if (w.Indicator != 0)
            {
                Var(o, w.SrcLen);
                Var(o, w.SrcPos);
            }

            var d = new List<byte>();
            Var(d, w.TargetLen);
            d.Add(w.DeltaIndicator);
            Var(d, w.Data.Count);
            Var(d, w.Inst.Count);
            Var(d, w.Addr.Count);
            if (w.WithAdler)
            {
                var sum = w.AdlerOverride ?? Adler(w.Expected);
                d.AddRange([(byte)(sum >> 24), (byte)(sum >> 16), (byte)(sum >> 8), (byte)sum]);
            }

            d.AddRange(w.Data);
            d.AddRange(w.Inst);
            d.AddRange(w.Addr);
            Var(o, d.Count);
            o.AddRange(d);
        }

        return [.. o];
    }

    /// <summary>The app header section (xdelta3 writes the file names there).</summary>
    public static byte[] AppHeader(string text)
    {
        var l = new List<byte>();
        var b = Encoding.UTF8.GetBytes(text);
        Var(l, b.Length);
        l.AddRange(b);
        return [.. l];
    }
}

/// <summary>V183-4: the xdelta / VCDIFF decoder, driven by tiny hand-built patches (format: plans/V183-1.md part 3).</summary>
public sealed class VcdiffPatcherTests
{
    private static readonly byte[] Source = Encoding.ASCII.GetBytes("ABCDEFGHIJKLMNOP");

    private static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);

    private static byte[] Decode(byte[] patch, byte[]? source = null) => VcdiffPatcher.Apply(patch, source ?? Source);

    [Fact]
    public void AnAddWritesItsBytesAndARunRepeatsOne()
    {
        var add = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("HELLO")).Add(Ascii("HELLO"))]);
        var run = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("xxxxxxx")).Run((byte)'x', 7)]);

        Assert.Equal(Ascii("HELLO"), Decode(add));
        Assert.Equal(Ascii("xxxxxxx"), Decode(run));
    }

    [Fact]
    public void ASizeBiggerThanOneVarintByteIsRead()
    {
        var big = new byte[300];
        for (var i = 0; i < big.Length; i++)
        {
            big[i] = (byte)i;
        }

        var patch = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(big).Add(big)]);

        Assert.Equal(big, Decode(patch));
    }

    [Fact]
    public void CopiesReadTheSourceSegmentByAddress()
    {
        var self = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("CDEF")).FromSource(0, 16).Copy(0, 4, 2)]);
        var partial = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("DEFD")).FromSource(2, 4).Copy(0, 4, 1)]);

        Assert.Equal(Ascii("CDEF"), Decode(self));

        // The segment is "CDEF"; address 1 runs past its end into the window's own first byte, which is "D" by then.
        Assert.Equal(Ascii("DEFD"), Decode(partial));
    }

    [Fact]
    public void HereNearAndSameAddressesFollowTheCacheRules()
    {
        // HERE: the window starts at 16 (after the source), so after "xy" here = 18 and 18 - 14 = 4 = "E".
        var here = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("xyEFGH")).FromSource(0, 16).Add(Ascii("xy")).Copy(1, 4, 14)]);

        // NEAR: the first copy caches address 2 in slot 0, so NEAR slot 0 + 3 = 5 = "F".
        var near = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("CDEFFGHI")).FromSource(0, 16).Copy(0, 4, 2).Copy(2, 4, 3)]);

        // SAME: address 3 is cached under 3 % 768, so SAME slot 0 byte 3 gives 3 again.
        var same = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("DEFGDEFG")).FromSource(0, 16).Copy(0, 4, 3).Copy(6, 4, 3)]);

        Assert.Equal(Ascii("xyEFGH"), Decode(here));
        Assert.Equal(Ascii("CDEFFGHI"), Decode(near));
        Assert.Equal(Ascii("DEFGDEFG"), Decode(same));
    }

    [Fact]
    public void ACopyMayReadWhatItIsWriting()
    {
        var patch = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("abababab")).Add(Ascii("ab")).Copy(1, 6, 2)]);

        Assert.Equal(Ascii("abababab"), Decode(patch));
    }

    [Theory]
    [InlineData(1, 100_000)]
    [InlineData(3, 100_001)]
    [InlineData(7, 4_000_003)]
    [InlineData(7, 3)] // distance longer than the copy: one plain copy (review of 1.84.0, minor 2)
    [InlineData(5, 2)]
    public void AHugeOverlappingCopyRepeatsItsPatternExactly(int distance, int count)
    {
        // A copy at distance d of n bytes repeats the last d bytes (review of 1.83.0, finding 5: it used to run d bytes a pass).
        var seed = Ascii("abcdefg")[..distance];
        var expected = new byte[distance + count];
        for (var i = 0; i < expected.Length; i++)
        {
            expected[i] = seed[i % distance];
        }

        var patch = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(expected).Add(seed).Copy(1, count, (byte)distance)]);

        Assert.Equal(expected, Decode(patch));
    }

    [Fact]
    public void ACopyThatStartsInTheSourceRunsOnIntoTheOutputItIsWriting()
    {
        // Review of 1.84.0, minor 2: address 14 is "OP" at the end of the source, then the window's own "XY", then the copy
        // reads its own first two output bytes again ("OP"): O P X Y O P.
        var patch = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("XYOPXYOP")).FromSource(0, 16).Add(Ascii("XY")).Copy(0, 6, 14)]);

        Assert.Equal(Ascii("XYOPXYOP"), Decode(patch));
    }

    [Fact]
    public void CombinedAndShortCodesFromTheDefaultTableAreDecoded()
    {
        // 163 = ADD 1 + COPY 4 (mode 0); 247 = COPY 4 (mode 0) + ADD 1; 20 = COPY 4 (mode 0); 2 = ADD 1.
        var patch = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("ZABCDEFGHYCDEFQ")).FromSource(0, 16)
            .Raw(163, data: Ascii("Z"), addr: [0])
            .Raw(247, data: Ascii("Y"), addr: [4])
            .Raw(20, addr: [2])
            .Raw(2, data: Ascii("Q"))]);

        Assert.Equal(Ascii("ZABCDEFGHYCDEFQ"), Decode(patch));
    }

    [Fact]
    public void ATargetSegmentReadsEarlierOutputAndWindowsJoin()
    {
        var patch = VcdiffTestEncoder.Build(
        [
            new VcdiffTestEncoder.Win(Ascii("12345678")).Add(Ascii("12345678")).Adler(),
            new VcdiffTestEncoder.Win(Ascii("3456")).FromTarget(2, 4).Copy(0, 4, 0).Adler(),
        ]);

        Assert.Equal(Ascii("123456783456"), Decode(patch));
    }

    [Fact]
    public void InspectReportsTheLeastSourceTheTargetLengthAndTheAppHeader()
    {
        var patch = VcdiffTestEncoder.Build(
            [
                new VcdiffTestEncoder.Win(Ascii("ABCD")).FromSource(0, 8).Copy(0, 4, 0),
                new VcdiffTestEncoder.Win(Ascii("IJKL")).FromSource(8, 8).Copy(0, 4, 0),
            ],
            hdr: 4,
            afterHdr: VcdiffTestEncoder.AppHeader("base.nds//hack.nds/"));

        var info = VcdiffPatcher.Inspect(patch);

        Assert.Equal(16, info.MinSourceLength);
        Assert.Equal(8, info.TargetLength);
        Assert.Equal(2, info.WindowCount);
        Assert.Equal("base.nds//hack.nds/", info.AppHeader);
        Assert.Equal(Ascii("ABCDIJKL"), Decode(patch));
    }

    [Fact]
    public void ARightSumPassesAWrongSumIsAChecksumFailureAndSkippingChecksAcceptsIt()
    {
        var good = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("CDEF")).FromSource(0, 16).Copy(0, 4, 2).Adler()]);
        var wrong = new VcdiffTestEncoder.Win(Ascii("CDEF")).FromSource(0, 16).Copy(0, 4, 2).Adler();
        wrong.AdlerOverride = 0xDEADBEEF;
        var badPatch = VcdiffTestEncoder.Build([wrong]);
        var otherGame = (byte[])Source.Clone();
        otherGame[2] = (byte)'z';

        Assert.Equal(Ascii("CDEF"), Decode(good));
        var ex = Assert.Throws<VcdiffChecksumException>(() => Decode(badPatch));
        Assert.Contains("window 1", ex.Message);
        Assert.Equal(Ascii("CDEF"), VcdiffPatcher.Apply(badPatch, Source, skipChecks: true));

        // A different base game fails the real sum the same way.
        Assert.Throws<VcdiffChecksumException>(() => Decode(good, otherGame));
    }

    [Fact]
    public void AnEmptyPatchWithNoWindowsMakesAnEmptyGame()
    {
        var patch = VcdiffTestEncoder.Build([]);

        Assert.Empty(Decode(patch));
        Assert.Equal(0, VcdiffPatcher.Inspect(patch).WindowCount);
    }

    [Fact]
    public void RomPatcherRecognisesTheHeaderAndReportsTheSourceLength()
    {
        var patch = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("CDEF")).FromSource(0, 16).Copy(0, 4, 2)]);

        Assert.Equal(PatchFormat.Vcdiff, RomPatcher.Detect(patch));
        var info = RomPatcher.Inspect(patch);
        Assert.Equal(PatchFormat.Vcdiff, info.Format);
        Assert.Equal(16, info.SourceSize);
        Assert.Equal(4, info.TargetSize);
        Assert.Null(info.SourceCrc32);
        Assert.Equal(Ascii("CDEF"), RomPatcher.Apply(patch, Source));
    }

    [Theory]
    [InlineData(1, "DJW")]
    [InlineData(2, "LZMA")]
    [InlineData(16, "FGK")]
    [InlineData(9, "unknown secondary compressor (id 9)")]
    public void ASecondaryCompressorIsRefusedByName(byte id, string name)
    {
        var patch = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("HELLO")).Add(Ascii("HELLO"))], hdr: 1, afterHdr: [id]);

        var ex = Assert.Throws<PatchException>(() => Decode(patch));
        Assert.Contains(name, ex.Message);
        Assert.Contains("-S none", ex.Message);
        Assert.Throws<PatchException>(() => VcdiffPatcher.Inspect(patch));
    }

    [Fact]
    public void ACompressedSectionACustomTableAndUnknownFlagsAreRefused()
    {
        var compressed = new VcdiffTestEncoder.Win(Ascii("HELLO")).Add(Ascii("HELLO"));
        compressed.DeltaIndicator = 1;
        var plain = new VcdiffTestEncoder.Win(Ascii("HELLO")).Add(Ascii("HELLO"));

        Assert.Contains("secondary compressor", Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([compressed]))).Message);
        Assert.Contains("instruction table", Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([plain], hdr: 2, afterHdr: [0]))).Message);
        Assert.Contains("unknown header flags", Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([plain], hdr: 0x80))).Message);
    }

    [Fact]
    public void MalformedPatchesAreRefusedWithAPlainLineNeverACrash()
    {
        var good = VcdiffTestEncoder.Build([new VcdiffTestEncoder.Win(Ascii("CDEF")).FromSource(0, 16).Copy(0, 4, 2).Adler()]);

        // Bad magic and every truncation.
        var badMagic = (byte[])good.Clone();
        badMagic[0] = 0;
        Assert.Throws<PatchException>(() => Decode(badMagic));
        for (var cut = 0; cut < good.Length; cut++)
        {
            if (cut == 5)
            {
                continue; // the header alone is a valid patch with no windows
            }

            var truncated = good[..cut];
            Assert.Throws<PatchException>(() => Decode(truncated));
        }

        // A copy that starts past everything it can read.
        var past = new VcdiffTestEncoder.Win(Ascii("CDEF")).FromSource(0, 16).Copy(0, 4, 20);
        Assert.Contains("outside", Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([past]))).Message);

        // A window that decodes shorter or longer than it says.
        var shorter = new VcdiffTestEncoder.Win(Ascii("CDEF")).FromSource(0, 16).Copy(0, 4, 2);
        shorter.TargetLen = 6;
        var longer = new VcdiffTestEncoder.Win(Ascii("CDEF")).FromSource(0, 16).Copy(0, 4, 2);
        longer.TargetLen = 3;
        Assert.Contains("wrong length", Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([shorter]))).Message);
        Assert.Contains("past the end", Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([longer]))).Message);

        // An ADD with no bytes behind it and a RUN with no byte.
        var noData = new VcdiffTestEncoder.Win(Ascii("HELLO"));
        noData.Inst.AddRange([1, 5]);
        var noRun = new VcdiffTestEncoder.Win(Ascii("xx"));
        noRun.Inst.AddRange([0, 2]);
        Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([noData])));
        Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([noRun])));

        // A window reading more of the base than the base has, and both flags at once.
        var tooFar = new VcdiffTestEncoder.Win(Ascii("CDEF")).FromSource(8, 16).Copy(0, 4, 2);
        Assert.Contains("wrong game", Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([tooFar]))).Message);
        var both = new VcdiffTestEncoder.Win(Ascii("CDEF")).FromSource(0, 16).Copy(0, 4, 2);
        both.Indicator = 3;
        Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([both])));

        // A target segment that reads output not written yet.
        var early = new VcdiffTestEncoder.Win(Ascii("CDEF")).FromTarget(0, 4).Copy(0, 4, 0);
        Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([early])));
    }

    [Fact]
    public void AnAbsurdlyLongNumberOrGameSizeIsCorruptNotAnAllocation()
    {
        var tooLong = new List<byte> { 0xD6, 0xC3, 0xC4, 0x00, 0x00, 0x00 };
        tooLong.AddRange(Enumerable.Repeat((byte)0xFF, 12));
        tooLong.Add(0x01);
        Assert.Contains("too long", Assert.Throws<PatchException>(() => Decode([.. tooLong])).Message);

        var huge = new VcdiffTestEncoder.Win(Ascii("HELLO")).Add(Ascii("HELLO"));
        huge.TargetLen = 1L << 40;
        Assert.Contains("far larger", Assert.Throws<PatchException>(() => Decode(VcdiffTestEncoder.Build([huge]))).Message);
        Assert.Contains("far larger", Assert.Throws<PatchException>(() => VcdiffPatcher.Inspect(VcdiffTestEncoder.Build([huge]))).Message);
    }
}
