using System.Text;
using Xunit;

namespace Tallgrass.Core.Tests;

/// <summary>V183-3: the BSP interpreter, driven by tiny hand-assembled scripts (operand table: plans/V183-3.md).</summary>
public sealed class BspPatcherTests
{
    private readonly record struct W(uint Value);

    private readonly record struct Var(byte Number);

    private readonly record struct Byte1(byte Value);

    private readonly record struct Half2(ushort Value);

    private readonly record struct Lab(string Name);

    /// <summary>Byte list with named positions: an operand is W (word), Var (variable), B/H (immediates) or Lab (a word address).</summary>
    private sealed class Asm
    {
        private readonly List<byte> _b = [];
        private readonly Dictionary<string, int> _labels = [];
        private readonly List<(int At, string Name)> _fixups = [];

        public int Pos => _b.Count;

        public Asm Op(byte op, params object[] operands)
        {
            _b.Add(op);
            foreach (var o in operands)
            {
                switch (o)
                {
                    case W w: AddWord(w.Value); break;
                    case Var v: _b.Add(v.Number); break;
                    case Byte1 b: _b.Add(b.Value); break;
                    case Half2 h: _b.Add((byte)h.Value); _b.Add((byte)(h.Value >> 8)); break;
                    case Lab l: _fixups.Add((_b.Count, l.Name)); AddWord(0); break;
                    default: throw new ArgumentException("operand");
                }
            }

            return this;
        }

        public Asm Label(string name)
        {
            _labels[name] = _b.Count;
            return this;
        }

        public Asm Bytes(params byte[] data)
        {
            _b.AddRange(data);
            return this;
        }

        public Asm Str(string name, string text) => Label(name).Bytes([.. new UTF8Encoding(false).GetBytes(text), 0]);

        public Asm WordData(uint value)
        {
            AddWord(value);
            return this;
        }

        public Asm LabelWord(string name)
        {
            _fixups.Add((_b.Count, name));
            AddWord(0);
            return this;
        }

        public int At(string name) => _labels[name];

        public byte[] Build()
        {
            var r = _b.ToArray();
            foreach (var (at, name) in _fixups)
            {
                BitConverter.TryWriteBytes(r.AsSpan(at), (uint)_labels[name]);
            }

            return r;
        }

        private void AddWord(uint x)
        {
            for (var i = 0; i < 4; i++)
            {
                _b.Add((byte)(x >> (8 * i)));
            }
        }
    }

    private static Var V(byte n) => new(n);

    private static Byte1 B(byte x) => new(x);

    private static W Wd(uint x) => new(x);

    private static BspResult Run(Asm a, byte[]? source = null, Func<string, IReadOnlyList<string>, int?>? menu = null, long maxSteps = 100_000)
        => BspPatcher.Apply(a.Build(), source ?? new byte[16], menu, maxSteps);

    private static uint WordAt(byte[] data, int at) => BitConverter.ToUInt32(data, at);

    private static string Fails(Asm a, byte[]? source = null, long maxSteps = 100_000)
        => Assert.ThrowsAny<PatchException>(() => Run(a, source, null, maxSteps)).Message;

    /// <summary>Writes the given variables as words from the start of the file and exits 0.</summary>
    private static Asm WriteWords(Asm a, params byte[] vars)
    {
        a.Op(0x60, Wd(0));
        foreach (var n in vars)
        {
            a.Op(0x1d, V(n));
        }

        return a.Op(0x06, Wd(0));
    }

    [Fact]
    public void WriteByteThenExitZeroPatchesTheGame()
    {
        var patch = new byte[] { 0x18, 0x41, 0x06, 0, 0, 0, 0 };
        var result = BspPatcher.Apply(patch, new byte[4], null, 1000);
        Assert.Equal(new byte[] { 0x41, 0, 0, 0 }, result.Output);
        Assert.Equal(string.Empty, result.Message);
    }

    [Fact]
    public void ANonZeroExitRefusesWithTheScriptsOwnMessage()
    {
        var a = new Asm().Op(0x68, new Lab("m")).Op(0x06, Wd(1)).Str("m", "Wrong game version.");
        Assert.Equal("Wrong game version.", Fails(a));
        var b = new Asm().Op(0x06, Wd(3));
        Assert.Contains("exit 3", Fails(b));
    }

    [Fact]
    public void ASuccessfulScriptReturnsWhatItPrinted()
    {
        var a = new Asm().Op(0x68, new Lab("m")).Op(0x06, Wd(0)).Str("m", "Patched OK");
        Assert.Equal("Patched OK", Run(a).Message);
    }

    [Fact]
    public void Sha1CheckGivesTheMaskOfDifferingBytes()
    {
        var expected = Convert.FromHexString("ff39a3ee5eff4b0d3255bfef95601890afd80709");
        var a = new Asm().Op(0x16, V(0), new Lab("sha"));
        WriteWords(a, 0).Label("sha").Bytes(expected);
        Assert.Equal(0x21u, WordAt(Run(a, []).Output, 0));

        var good = Convert.FromHexString("da39a3ee5e6b4b0d3255bfef95601890afd80709");
        var b = new Asm().Op(0x16, V(0), new Lab("sha"));
        WriteWords(b, 0).Label("sha").Bytes(good);
        Assert.Equal(0u, WordAt(Run(b, []).Output, 0));
    }

    [Fact]
    public void ArithmeticWrapsAndFollowsTheSpecVectors()
    {
        var a = new Asm()
            .Op(0xb8, V(0), V(1), Wd(0x12345678), Wd(0x87654321)) // longmul lo=v0 hi=v1
            .Op(0x84, V(2), Wd(0xfedcba98)).Op(0x84, V(3), Wd(0x76543210)) // acc lo=v2 hi=v3
            .Op(0xbc, V(2), V(3), Wd(0x01234567), Wd(0x89abcdef)) // longmulacum
            .Op(0x20, V(4), Wd(0xffffffff), Wd(2)) // add wraps
            .Op(0x24, V(5), Wd(1), Wd(2)) // subtract wraps
            .Op(0x28, V(6), Wd(6), Wd(7)) // multiply
            .Op(0x2c, V(7), Wd(100), Wd(7)) // divide
            .Op(0x30, V(8), Wd(100), Wd(7)) // remainder
            .Op(0x34, V(9), Wd(0xff00), Wd(0x0ff0)) // and
            .Op(0x38, V(10), Wd(0xff00), Wd(0x0ff0)) // or
            .Op(0x3c, V(11), Wd(0xff00), Wd(0x0ff0)); // xor
        var o = Run(WriteWords(a, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11), new byte[64]).Output;
        Assert.Equal(
            new uint[] { 0x70b88d78, 0x09a0cd05, 0xc82b00c1, 0x76f0d5ae, 1, 0xffffffff, 42, 14, 2, 0x0f00, 0xfff0, 0xf0f0 },
            Enumerable.Range(0, 12).Select(i => WordAt(o, i * 4)).ToArray());
    }

    [Fact]
    public void CarryBorrowAndTheSameVariableRules()
    {
        var a = new Asm()
            .Op(0x84, V(1), Wd(0)) // carry counter
            .Op(0xb0, V(0), V(1), Wd(0xffffffff), Wd(2)) // addcarry: sum 1, carry 1
            .Op(0x84, V(3), Wd(5)) // borrow counter
            .Op(0xb4, V(2), V(3), Wd(1), Wd(2)) // subborrow: 0xffffffff, borrow v3 5 -> 4
            .Op(0xb8, V(6), V(6), Wd(0x10000), Wd(0x10000)); // longmul with lo == hi stores the high word only
        var o = Run(WriteWords(a, 0, 1, 2, 3, 6), new byte[32]).Output;
        Assert.Equal(1u, WordAt(o, 0));
        Assert.Equal(1u, WordAt(o, 4));
        Assert.Equal(0xffffffffu, WordAt(o, 8));
        Assert.Equal(4u, WordAt(o, 12));
        Assert.Equal(1u, WordAt(o, 16));
    }

    [Fact]
    public void ShiftsRotateAndTheVariableCount()
    {
        var a = new Asm()
            .Op(0xab, B(0x44), V(0), Wd(0x12345678)) // rotateleft 4
            .Op(0xab, B(0x24), V(1), Wd(0x12345678)) // shiftright 4
            .Op(0xab, B(0x04), V(2), Wd(0x12345678)) // shiftleft 4
            .Op(0xab, B(0x64), V(3), Wd(0x80000000)) // shiftrightarith 4
            .Op(0x84, V(9), Wd(8))
            .Op(0xab, B(0x00), V(4), Wd(0x000000ff), V(9)) // shiftleft by variable (8)
            .Op(0x84, V(9), Wd(0))
            .Op(0xab, B(0x00), V(5), Wd(0x000000ff), V(9)); // variable count 0 = no shift
        var o = Run(WriteWords(a, 0, 1, 2, 3, 4, 5), new byte[32]).Output;
        Assert.Equal(
            new uint[] { 0x23456781, 0x01234567, 0x23456780, 0xf8000000, 0xff00, 0xff },
            Enumerable.Range(0, 6).Select(i => WordAt(o, i * 4)).ToArray());
    }

    [Fact]
    public void ConditionalJumpsFollowTheComparison()
    {
        var a = new Asm()
            .Op(0x84, V(0), Wd(5))
            .Op(0x40, V(0), Wd(6), new Lab("less")) // iflt 5 < 6 -> jump
            .Op(0x18, B(0xee)).Op(0x06, Wd(0))
            .Label("less")
            .Op(0x54, V(0), Wd(5), new Lab("bad")) // ifne 5 != 5 false -> falls through
            .Op(0x18, B(0x11)).Op(0x06, Wd(0))
            .Label("bad").Op(0x18, B(0xdd)).Op(0x06, Wd(0));
        Assert.Equal(0x11, Run(a).Output[0]);
    }

    [Fact]
    public void FileReadsWritesAndThePointerWork()
    {
        var source = Enumerable.Range(1, 16).Select(i => (byte)i).ToArray();
        var a = new Asm()
            .Op(0x60, Wd(2))
            .Op(0x0c, V(0)) // readbyte -> 3, pointer 3
            .Op(0x0d, V(1)) // readhalfword at 3 -> 0x0504, pointer 5
            .Op(0x0f, V(2)) // pos
            .Op(0x0b, V(3)) // length
            .Op(0xac, V(4)) // getfilebyte (no move)
            .Op(0x0f, V(5));
        var o = Run(WriteWords(a, 0, 1, 2, 3, 4, 5), source).Output;
        Assert.Equal(new uint[] { 3, 0x0504, 5, 16, 6, 5 }, Enumerable.Range(0, 6).Select(i => WordAt(o, i * 4)).ToArray());
    }

    [Fact]
    public void LockPositionKeepsTheWritePointerStill()
    {
        var a = new Asm().Op(0x80).Op(0x18, B(1)).Op(0x18, B(2)).Op(0x81).Op(0x18, B(3)).Op(0x18, B(4)).Op(0x06, Wd(0));
        Assert.Equal(new byte[] { 3, 4, 0 }, Run(a, new byte[3]).Output);
    }

    [Fact]
    public void TruncateGrowAndTruncateAtThePointer()
    {
        var source = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, Run(new Asm().Op(0x1e, Wd(4)).Op(0x06, Wd(0)), source).Output);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 0, 0 }, Run(new Asm().Op(0x1e, Wd(10)).Op(0x06, Wd(0)), source).Output);
        Assert.Equal(new byte[] { 1, 2 }, Run(new Asm().Op(0x60, Wd(2)).Op(0x82).Op(0x06, Wd(0)), source).Output);
    }

    [Fact]
    public void WritingPastTheEndExtendsWithZeros()
    {
        var a = new Asm().Op(0x60, Wd(6)).Op(0x18, B(9)).Op(0x06, Wd(0));
        Assert.Equal(new byte[] { 1, 2, 0, 0, 0, 0, 9 }, Run(a, new byte[] { 1, 2 }).Output);
    }

    [Fact]
    public void FillAndWriteDataAndXorData()
    {
        var a = new Asm()
            .Op(0x70, Wd(3), B(0xaa)) // fillbyte 3 x 0xaa at 0..2
            .Op(0x7c, new Lab("d"), Wd(2)) // writedata 2 bytes at 3..4
            .Op(0x60, Wd(0))
            .Op(0x6c, new Lab("d"), Wd(2)) // xordata 2 bytes at 0..1
            .Op(0x06, Wd(0))
            .Label("d").Bytes(0x0f, 0xf0);
        Assert.Equal(new byte[] { 0xa5, 0x5a, 0xaa, 0x0f, 0xf0 }, Run(a, []).Output);
    }

    [Fact]
    public void AnEmbeddedIpsPatchIsAppliedRelativeToThePointer()
    {
        var a = new Asm()
            .Op(0x60, Wd(4))
            .Op(0x86, V(0), new Lab("ips"))
            .Op(0x60, Wd(0))
            .Op(0x1d, V(0)) // end address of the IPS, written at the start
            .Op(0x06, Wd(0))
            .Label("ips")
            .Bytes("PATCH"u8.ToArray())
            .Bytes(0, 0, 1, 0, 2, 0xaa, 0xbb) // offset 1 size 2
            .Bytes(0, 0, 8, 0, 0, 0, 3, 0xcc) // offset 8, RLE 3 x 0xcc
            .Bytes("EOF"u8.ToArray())
            .Label("end");
        var o = Run(a, new byte[16]).Output;
        Assert.Equal((uint)a.At("end"), WordAt(o, 0));
        Assert.Equal(new byte[] { 0xaa, 0xbb }, o[5..7]);
        Assert.Equal(new byte[] { 0xcc, 0xcc, 0xcc }, o[12..15]);
    }

    [Fact]
    public void AnEmbeddedIpsPatchMustStartWithPatch()
    {
        var a = new Asm().Op(0x86, V(0), new Lab("x")).Op(0x06, Wd(0)).Label("x").Bytes("NOPE!"u8.ToArray());
        Assert.Contains("PATCH", Fails(a));
    }

    [Fact]
    public void ANestedPatchSharesTheFileAndReturnsItsStatus()
    {
        var child = new Asm().Op(0x18, B(0x55)).Op(0x06, Wd(7));
        var a = new Asm().Op(0x94, V(0), new Lab("child"), Wd((uint)child.Pos));
        a.Op(0x1d, V(0)).Op(0x06, Wd(0)).Label("child").Bytes(child.Build());
        // the child writes 0x55 at 0 and moves the shared pointer to 1; the parent then writes the status at 1
        var o = Run(a, new byte[8]).Output;
        Assert.Equal(0x55, o[0]);
        Assert.Equal(7u, BitConverter.ToUInt32(o, 1));
    }

    [Fact]
    public void AFatalErrorInANestedPatchAbortsEverything()
    {
        var child = new Asm().Bytes(0xc0);
        var a = new Asm().Op(0x94, V(0), new Lab("child"), Wd((uint)child.Pos)).Op(0x06, Wd(0)).Label("child").Bytes(child.Build());
        Assert.Contains("does not exist", Fails(a));
    }

    [Fact]
    public void NestingDeeperThanFourStops()
    {
        // a patch that runs itself: bsppatch #0, address 0, length = the whole patch
        var a = new Asm().Op(0x94, V(0), Wd(0), Wd(15)).Op(0x06, Wd(0));
        Assert.Equal(15, a.Pos);
        Assert.Contains("nested", Fails(a));
    }

    [Fact]
    public void TheStackReadsWritesAndShiftsBySignedPosition()
    {
        var a = new Asm()
            .Op(0x08, Wd(10)).Op(0x08, Wd(20)).Op(0x08, Wd(30))
            .Op(0xaa, V(0)) // size 3
            .Op(0x8c, V(1), Wd(0)) // top 30
            .Op(0x8c, V(2), Wd(0xffffffff)) // -1 = oldest 10
            .Op(0x88, Wd(1), Wd(99)) // below the top = 99
            .Op(0x0a, V(3)).Op(0x0a, V(4)).Op(0x0a, V(5)); // 30, 99, 10
        var o = Run(WriteWords(a, 0, 1, 2, 3, 4, 5), new byte[32]).Output;
        Assert.Equal(new uint[] { 3, 30, 10, 30, 99, 10 }, Enumerable.Range(0, 6).Select(i => WordAt(o, i * 4)).ToArray());
    }

    [Fact]
    public void SetStackSizeAndStackShiftPushZerosAndPop()
    {
        var a = new Asm().Op(0xa8, Wd(3)).Op(0x8e, Wd(0xffffffff)).Op(0xaa, V(0)); // 3 zeros, shift -1 -> 2
        Assert.Equal(2u, WordAt(Run(WriteWords(a, 0)).Output, 0));
    }

    [Fact]
    public void JumpTableCallReturnAndTheConditionalReturns()
    {
        // the table sits right after the 2-byte jumptable instruction
        var code = new Asm().Op(0x84, V(0), Wd(1)).Op(0x83, V(0))
            .LabelWord("l0").LabelWord("l1").LabelWord("l2")
            .Label("l0").Op(0x18, B(10)).Op(0x06, Wd(0))
            .Label("l1").Op(0x18, B(11)).Op(0x06, Wd(0))
            .Label("l2").Op(0x18, B(12)).Op(0x06, Wd(0));
        Assert.Equal(11, Run(code).Output[0]);

        var calls = new Asm()
            .Op(0x04, new Lab("sub")).Op(0x18, B(2)).Op(0x06, Wd(0))
            .Label("sub").Op(0x84, V(0), Wd(0)).Op(0x90, V(0)) // retz with 0 returns: nothing below runs
            .Op(0x18, B(0x77)).Op(0x01);
        Assert.Equal(2, Run(calls).Output[0]);
        var calls2 = new Asm()
            .Op(0x04, new Lab("sub")).Op(0x18, B(2)).Op(0x06, Wd(0))
            .Label("sub").Op(0x84, V(0), Wd(0)).Op(0x91, V(0)) // retnz with 0 does not return
            .Op(0x18, B(0x77)).Op(0x01);
        Assert.Equal(new byte[] { 0x77, 2 }, Run(calls2, new byte[2]).Output);
    }

    [Fact]
    public void ReturnWithAnEmptyStackEndsTheScriptSuccessfully()
    {
        Assert.Equal(new byte[] { 5 }, Run(new Asm().Op(0x18, B(5)).Op(0x01).Op(0x18, B(6)), new byte[1]).Output);
    }

    [Fact]
    public void IncrementDecrementAndTheGetIncrementFamily()
    {
        var a = new Asm()
            .Op(0x84, V(0), Wd(9)).Op(0x9b, V(0)).Op(0x9b, V(0)).Op(0x9f, V(0)) // 10
            .Op(0x84, V(2), new Lab("d")).Op(0x98, V(3), V(2)); // getbyteinc: v3 = patch[d], v2 -> d + 1
        WriteWords(a, 0, 2, 3).Label("d").Bytes(7, 8);
        var o = Run(a, new byte[16]).Output;
        Assert.Equal(10u, WordAt(o, 0));
        Assert.Equal((uint)a.At("d") + 1, WordAt(o, 4));
        Assert.Equal(7u, WordAt(o, 8));
    }

    [Fact]
    public void MenuWithAnEmptyListNeedsNoAnswer()
    {
        var a = new Asm().Op(0x6a, V(0), new Lab("list"));
        WriteWords(a, 0).Label("list").WordData(0xffffffff);
        Assert.Equal(0xffffffffu, WordAt(Run(a).Output, 0));
    }

    private static Asm MenuScript()
    {
        var b = new Asm().Op(0x68, new Lab("q")).Op(0x6a, V(0), new Lab("list"));
        WriteWords(b, 0)
            .Str("q", "Pick one")
            .Str("s0", "Yes").Str("s1", "No")
            .Label("list").LabelWord("s0").LabelWord("s1").WordData(0xffffffff);
        return b;
    }

    [Fact]
    public void MenuAsksTheChooserAndStoresTheAnswer()
    {
        var b = MenuScript();
        IReadOnlyList<string>? seen = null;
        string? asked = null;
        var o = Run(b, null, (q, options) => { asked = q; seen = options; return 1; }).Output;
        Assert.Equal(1u, WordAt(o, 0));
        Assert.Equal(["Yes", "No"], seen);
        Assert.Equal("Pick one", asked);
    }

    [Fact]
    public void MenuWithoutAChooserRefusesThePatch()
    {
        var b = MenuScript();
        Assert.Contains("cannot answer", Assert.Throws<PatchException>(() => Run(b)).Message);
        Assert.Contains("cannot answer", Assert.Throws<PatchException>(() => Run(b, null, (_, _) => null)).Message);
        Assert.Contains("not one of", Assert.Throws<PatchException>(() => Run(b, null, (_, _) => 5)).Message);
    }

    [Fact]
    public void TheTextBufferBuildsLinesFromStringsCharsAndNumbers()
    {
        var a = new Asm()
            .Op(0xa0, new Lab("ab")).Op(0xa2, Wd(0x63)).Op(0xa4, Wd(42)).Op(0xa6) // printbuf -> "abc42"
            .Op(0xa0, new Lab("ab")).Op(0xa7) // clearbuf drops it
            .Op(0xa2, Wd(0)) // char 0 is valid, then cleared by printbuf into a line
            .Op(0x68, new Lab("end"))
            .Op(0x06, Wd(0))
            .Str("ab", "ab").Str("end", "done");
        var message = Run(a).Message;
        Assert.Equal("abc42\ndone", message);
    }

    [Fact]
    public void CharactersOutsideUnicodeAreFatal()
    {
        Assert.Contains("character", Fails(new Asm().Op(0xa2, Wd(0xd800))));
        Assert.Contains("character", Fails(new Asm().Op(0xa2, Wd(0x110000))));
    }

    [Fact]
    public void InvalidUtf8TextIsFatal()
    {
        var a = new Asm().Op(0x68, new Lab("bad")).Op(0x06, Wd(0)).Label("bad").Bytes(0xff, 0xfe, 0);
        Assert.Contains("UTF-8", Fails(a));
    }

    [Theory]
    [InlineData(0xc0)]
    [InlineData(0xff)]
    [InlineData(0xd5)]
    public void UndefinedOpcodesAreFatal(int op)
    {
        Assert.Contains("does not exist", Fails(new Asm().Bytes((byte)op)));
    }

    [Fact]
    public void MalformedScriptsFailWithAPlainMessageNotACrash()
    {
        Assert.Contains("past the end of the patch", Fails(new Asm().Bytes(0x06, 0x00))); // exit W cut short
        Assert.Contains("past the end of the patch", Fails(new Asm().Op(0x02, Wd(0x1000)))); // jump outside
        Assert.Contains("past the end of the patch", Fails(new Asm().Bytes(0x00))); // falls off the end
        Assert.Contains("divided by zero", Fails(new Asm().Op(0x2c, V(0), Wd(5), Wd(0))));
        Assert.Contains("divided by zero", Fails(new Asm().Op(0x30, V(0), Wd(5), Wd(0))));
        Assert.Contains("empty stack", Fails(new Asm().Op(0x0a, V(0))));
        Assert.Contains("past the end of the game", Fails(new Asm().Op(0x0c, V(0)), []));
        Assert.Throws<BspReadPastGameException>(() => Run(new Asm().Op(0x0c, V(0)), []));
        Assert.Contains("before the start", Fails(new Asm().Op(0x64, Wd(1))));
        Assert.Contains("stack position", Fails(new Asm().Op(0x8c, V(0), Wd(5))));
        Assert.Contains("past the end of the patch", Fails(new Asm().Op(0x7c, Wd(0), Wd(500)))); // writedata beyond patch
    }

    [Fact]
    public void AnInfiniteLoopStopsAtTheStepCap()
    {
        var a = new Asm().Label("top").Op(0x02, new Lab("top"));
        Assert.Contains("too long", Fails(a, null, 1000));
    }

    [Fact]
    public void FillingPastTheBufferCapStops()
    {
        Assert.Contains("64 MB", Fails(new Asm().Op(0x70, Wd(0x10000000), B(1))));
        Assert.Contains("64 MB", Fails(new Asm().Op(0x1e, Wd(0x10000000))));
        Assert.Contains("64 MB", Fails(new Asm().Op(0x60, Wd(0x7fffffff)).Op(0x18, B(1))));
    }

    [Fact]
    public void RefillingTheGameForeverStopsAtTheWorkCap()
    {
        // V183-8 review: each step may touch up to 64 MB, so the step cap alone does not bound the work.
        var a = new Asm().Label("top").Op(0x60, Wd(0)).Op(0x70, Wd(1000), B(1)).Op(0x02, new Lab("top"));
        var e = Assert.Throws<PatchException>(() => BspPatcher.Apply(a.Build(), new byte[16], null, 1_000_000, 100_000));
        Assert.Contains("too much work", e.Message);
    }

    [Fact]
    public void ATextLongerThanTheCapIsRefusedNotDecoded()
    {
        // V183-8 review: 256 menu options naming one huge string used to decode it 256 times.
        var b = new Asm().Op(0x6a, V(0), new Lab("list"));
        WriteWords(b, 0).Str("s0", new string('a', BspPatcher.MaxText + 1)).Label("list");
        for (var i = 0; i < 256; i++)
        {
            b.LabelWord("s0");
        }

        b.WordData(0xffffffff);
        Assert.Contains("longer than 64 KB", Assert.Throws<PatchException>(() => Run(b, null, (_, _) => 0)).Message);
        var shortText = new Asm().Op(0x6a, V(0), new Lab("list"));
        WriteWords(shortText, 0).Str("s0", new string('a', BspPatcher.MaxText - 1)).Label("list").LabelWord("s0").WordData(0xffffffff);
        Assert.Equal(0u, WordAt(Run(shortText, null, (_, _) => 0).Output, 0));
    }

    [Fact]
    public void PushingForeverStopsAtTheStackCap()
    {
        var a = new Asm().Label("top").Op(0x08, Wd(1)).Op(0x02, new Lab("top"));
        Assert.Contains("stack", Fails(a, null, 10_000_000));
    }

    [Fact]
    public void ARealPatchSizeIsRefusedWhenEmptyOrHuge()
    {
        Assert.Throws<PatchException>(() => BspPatcher.Apply([], new byte[4]));
        Assert.Throws<PatchException>(() => BspPatcher.Apply(new byte[] { 1 }, new byte[BspPatcher.MaxBuffer + 1]));
    }

    [Fact]
    public void StackResizeLoopIsStoppedByTheWorkCap()
    {
        // Repeatedly growing the stack to 100k elements and shrinking back to 0 must be charged to maxWork.
        var a = new Asm()
            .Label("loop")
            .Op(0xa8, Wd(100_000))
            .Op(0xa8, Wd(0))
            .Op(0x02, new Lab("loop"));
        var ex = Assert.Throws<PatchException>(() => BspPatcher.Apply(a.Build(), new byte[16], null, maxSteps: 100_000, maxWork: 1_000_000));
        Assert.Contains("too much work", ex.Message);
    }
}
