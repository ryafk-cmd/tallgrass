using System.Numerics;
using System.Text;

namespace Tallgrass.Core;

/// <summary>What a BSP script produced: the patched file and the text it printed (task V183-3).</summary>
/// <summary>A script read beyond the end of the game it was given (task V184-RL, review of 1.84.0 minor 3): on a game that is not
/// the patch's own that is the game's refusal, so callers tell it apart by type, not by message text.</summary>
public sealed class BspReadPastGameException : PatchException
{
    public BspReadPastGameException()
        : base("The BSP patch cannot run: a script read past the end of the game.")
    {
    }
}

public sealed record BspResult(byte[] Output, string Message);

/// <summary>Runs a BSP ("binary scripted patch", aaaaaa123456789/bsp specification 0.6.0) over an in-memory copy of the
/// base game. The script can only read itself, read and write that one buffer, use its variables and stack, print and
/// ask a menu question: no file, process or network instruction exists, so nothing a patch says can run code. Every
/// limit (steps, bytes touched, buffer, stack, nesting, text) ends in a <see cref="PatchException"/>. Operand table: plans/V183-3.md.</summary>
public static class BspPatcher
{
    public const long DefaultMaxSteps = 200_000_000;
    /// <summary>Bytes a script may write, clear, copy, hash or read as text in total (V183-8 review): one step can touch 64 MB.</summary>
    public const long DefaultMaxWork = 4L * 1024 * 1024 * 1024;
    public const int MaxBuffer = 64 * 1024 * 1024;
    public const int MaxStack = 1_000_000;
    public const int MaxDepth = 4;
    public const int MaxText = 64 * 1024;
    private const int MaxMenuOptions = 256;

    /// <summary>Runs the script in <paramref name="patch"/> on <paramref name="source"/>. <paramref name="menu"/> answers a
    /// script's menu (text so far, options; null = no answer); without it a menu refuses the patch. A non-zero exit
    /// status or any fatal error throws <see cref="PatchException"/> carrying the script's own message when it printed one.</summary>
    public static BspResult Apply(
        ReadOnlySpan<byte> patch,
        ReadOnlySpan<byte> source,
        Func<string, IReadOnlyList<string>, int?>? menu = null,
        long maxSteps = DefaultMaxSteps,
        long maxWork = DefaultMaxWork)
    {
        if (patch.Length == 0 || patch.Length > MaxBuffer)
        {
            throw new PatchException("The BSP patch is empty or far larger than any real one.");
        }

        if (source.Length > MaxBuffer)
        {
            throw new PatchException("The game is larger than a BSP patch can handle (64 MB).");
        }

        var machine = new Machine(source, menu, maxSteps, maxWork);
        var status = machine.Run(patch.ToArray(), 0);
        var text = machine.Message;
        if (status != 0)
        {
            throw new PatchException(text.Length > 0
                ? text
                : $"The patch's own check refused this game (exit {status}).");
        }

        return new BspResult(machine.Output(), text);
    }

    private sealed class Machine
    {
        private static readonly UTF8Encoding Strict = new(false, true);
        private readonly Func<string, IReadOnlyList<string>, int?>? _menu;
        private readonly long _maxSteps;
        private readonly StringBuilder _lines = new();
        private byte[] _buf;
        private int _len;
        private uint _ptr;
        private bool _locked;
        private long _steps;
        private readonly long _maxWork;
        private long _work;
        private byte[]? _sha;

        public Machine(ReadOnlySpan<byte> source, Func<string, IReadOnlyList<string>, int?>? menu, long maxSteps, long maxWork)
        {
            _buf = source.ToArray();
            _len = _buf.Length;
            _menu = menu;
            _maxSteps = maxSteps;
            _maxWork = maxWork;
        }

        /// <summary>Counts bytes touched against the work cap: the step cap alone lets each step fill or hash 64 MB.</summary>
        private void Charge(ulong bytes)
        {
            _work += (long)Math.Min(bytes, (ulong)long.MaxValue / 2);
            if (_work > _maxWork)
            {
                throw Fail("the script did too much work (more than " + (_maxWork / (1024 * 1024)).ToString(System.Globalization.CultureInfo.InvariantCulture) + " MB written, copied or hashed)");
            }
        }

        public string Message => _lines.ToString().TrimEnd('\n');

        public byte[] Output() => _buf.AsSpan(0, _len).ToArray();

        private static PatchException Fail(string why) => new("The BSP patch cannot run: " + why + ".");

        /// <summary>Executes one script (the top one or a nested bsppatch) and returns its exit status.</summary>
        public uint Run(byte[] patch, int depth)
        {
            var v = new uint[256];
            var st = new List<uint>();
            var msg = new StringBuilder();
            var msgFull = false;
            uint ip = 0;

            byte U8()
            {
                if (ip >= (uint)patch.Length)
                {
                    throw Fail("a script ran past the end of the patch");
                }

                return patch[ip++];
            }

            uint Word()
            {
                uint r = 0;
                for (var i = 0; i < 4; i++)
                {
                    r |= (uint)U8() << (8 * i);
                }

                return r;
            }

            uint Half() => U8() | ((uint)U8() << 8);

            uint Any(bool isVar) => isVar ? v[U8()] : Word();

            uint Imm(bool isVar, int size) => isVar ? v[U8()] : size == 1 ? U8() : Half();

            (uint, uint) Two(int n) => (Any((n & 2) != 0), Any((n & 1) != 0));

            ReadOnlySpan<byte> PatchAt(uint addr, ulong n)
            {
                if ((ulong)addr + n > (ulong)patch.Length)
                {
                    throw Fail("a script read past the end of the patch");
                }

                return patch.AsSpan((int)addr, (int)n);
            }

            uint PatchValue(uint addr, int size)
            {
                uint r = 0;
                var s = PatchAt(addr, (ulong)size);
                for (var i = 0; i < size; i++)
                {
                    r |= (uint)s[i] << (8 * i);
                }

                return r;
            }

            string Str(uint addr)
            {
                var end = addr;
                while (true)
                {
                    if (end >= (uint)patch.Length)
                    {
                        throw Fail("a text ran past the end of the patch");
                    }

                    if (patch[end] == 0)
                    {
                        break;
                    }

                    if (end - addr >= MaxText)
                    {
                        throw Fail("a text is longer than 64 KB");
                    }

                    end++;
                }

                Charge(end - addr);

                try
                {
                    return Strict.GetString(patch.AsSpan((int)addr, (int)(end - addr)));
                }
                catch (DecoderFallbackException)
                {
                    throw Fail("a text is not valid UTF-8");
                }
            }

            void Push(uint x)
            {
                if (st.Count >= MaxStack)
                {
                    throw Fail("the stack grew past its limit");
                }

                st.Add(x);
            }

            uint Pop()
            {
                if (st.Count == 0)
                {
                    throw Fail("a script took a value from an empty stack");
                }

                var x = st[^1];
                st.RemoveAt(st.Count - 1);
                return x;
            }

            void Resize(long n)
            {
                if (n > MaxStack)
                {
                    throw Fail("the stack grew past its limit");
                }

                if (n < 0)
                {
                    throw Fail("a script took more values from the stack than it holds");
                }

                if (n < st.Count)
                {
                    st.RemoveRange((int)n, st.Count - (int)n);
                }
                else if (n > st.Count)
                {
                    var grow = n - st.Count;
                    Charge((ulong)grow * 4);
                    st.AddRange(new uint[grow]);
                }
            }

            int StackIndex(uint raw)
            {
                var p = (int)raw;
                var n = st.Count;
                if (p >= 0)
                {
                    return p < n ? n - 1 - p : throw Fail("a script used a stack position that does not exist");
                }

                var q = -(long)p;
                return q <= n ? (int)(q - 1) : throw Fail("a script used a stack position that does not exist");
            }

            void Print(string s)
            {
                if (_lines.Length < MaxText)
                {
                    _lines.Append(Clean(s)).Append('\n');
                }
            }

            void Append(string s)
            {
                if (msgFull)
                {
                    return;
                }

                if (msg.Length + s.Length > MaxText)
                {
                    var room = MaxText - msg.Length;
                    if (room > 0 && char.IsHighSurrogate(s[room - 1]))
                    {
                        room--;
                    }

                    msg.Append(s, 0, Math.Max(room, 0));
                    msgFull = true;
                    return;
                }

                msg.Append(s);
            }

            void Jump(uint to) => ip = to;

            uint Menu(uint listAt)
            {
                var options = new List<string>();
                var at = listAt;
                while (true)
                {
                    var pointer = PatchValue(at, 4);
                    if (pointer == 0xffffffff)
                    {
                        break;
                    }

                    if (options.Count >= MaxMenuOptions)
                    {
                        throw Fail("a menu has too many options");
                    }

                    options.Add(Clean(Str(pointer)));
                    at += 4;
                }

                if (options.Count == 0)
                {
                    return 0xffffffff;
                }

                var answer = _menu?.Invoke(Message, options)
                    ?? throw new PatchException("This patch asks a question Tallgrass cannot answer yet.");
                return answer >= 0 && answer < options.Count
                    ? (uint)answer
                    : throw Fail("the answer was not one of the menu options");
            }

            uint IpsPatch(uint start)
            {
                if (!PatchAt(start, 5).SequenceEqual("PATCH"u8))
                {
                    throw Fail("an embedded IPS patch does not start with PATCH");
                }

                var at = start + 5;
                while (true)
                {
                    var o = PatchAt(at, 3);
                    var offset = (uint)((o[0] << 16) | (o[1] << 8) | o[2]);
                    at += 3;
                    if (offset == 0x454f46)
                    {
                        return at;
                    }

                    var sz = PatchAt(at, 2);
                    var size = (sz[0] << 8) | sz[1];
                    at += 2;
                    if (size != 0)
                    {
                        var data = PatchAt(at, (ulong)size);
                        data.CopyTo(Window((ulong)_ptr + offset, (ulong)size));
                        at += (uint)size;
                    }
                    else
                    {
                        var rle = PatchAt(at, 3);
                        Window((ulong)_ptr + offset, (ulong)((rle[0] << 8) | rle[1])).Fill(rle[2]);
                        at += 3;
                    }
                }
            }

            while (true)
            {
                if (++_steps > _maxSteps)
                {
                    throw Fail("the script ran for too long (more than " + _maxSteps.ToString(System.Globalization.CultureInfo.InvariantCulture) + " steps)");
                }

                var op = U8();
                switch (op)
                {
                    case 0x00:
                        break;
                    case 0x01:
                        if (st.Count == 0)
                        {
                            return 0;
                        }

                        Jump(Pop());
                        break;
                    case 0x02:
                    case 0x03:
                        Jump(Any((op & 1) != 0));
                        break;
                    case 0x04:
                    case 0x05:
                        {
                            var to = Any((op & 1) != 0);
                            Push(ip);
                            Jump(to);
                            break;
                        }

                    case 0x06:
                    case 0x07:
                        return Any((op & 1) != 0);
                    case 0x08:
                    case 0x09:
                        Push(Any((op & 1) != 0));
                        break;
                    case 0x0a:
                        v[U8()] = Pop();
                        break;
                    case 0x0b:
                        v[U8()] = (uint)_len;
                        break;
                    case 0x0c:
                    case 0x0d:
                    case 0x0e:
                    case 0xac:
                    case 0xad:
                    case 0xae:
                        {
                            var size = 1 << ((op < 0xac ? op - 0x0c : op - 0xac) & 3);
                            var dest = U8();
                            v[dest] = FileValue(_ptr, size);
                            if (op < 0xac)
                            {
                                Advance(size);
                            }

                            break;
                        }

                    case 0x0f:
                        v[U8()] = _ptr;
                        break;
                    case >= 0x10 and <= 0x15:
                        {
                            var dest = U8();
                            v[dest] = PatchValue(Any((op & 1) != 0), 1 << ((op - 0x10) >> 1));
                            break;
                        }

                    case 0x16:
                    case 0x17:
                        {
                            var dest = U8();
                            var want = PatchAt(Any((op & 1) != 0), 20);
                            var have = ShaOfBuffer();
                            uint mask = 0;
                            for (var i = 0; i < 20; i++)
                            {
                                if (have[i] != want[i])
                                {
                                    mask |= 1u << i;
                                }
                            }

                            v[dest] = mask;
                            break;
                        }

                    case 0x18:
                    case 0x19:
                        WriteValue(Imm((op & 1) != 0, 1), 1);
                        break;
                    case 0x1a:
                    case 0x1b:
                        WriteValue(Imm((op & 1) != 0, 2), 2);
                        break;
                    case 0x1c:
                    case 0x1d:
                        WriteValue(Any((op & 1) != 0), 4);
                        break;
                    case 0x1e:
                    case 0x1f:
                        SetLength(Any((op & 1) != 0));
                        break;
                    case >= 0x20 and <= 0x3f:
                        {
                            var dest = U8();
                            var (a, b) = Two(op & 3);
                            v[dest] = ((op - 0x20) >> 2) switch
                            {
                                0 => a + b,
                                1 => a - b,
                                2 => a * b,
                                3 => b == 0 ? throw Fail("a script divided by zero") : a / b,
                                4 => b == 0 ? throw Fail("a script divided by zero") : a % b,
                                5 => a & b,
                                6 => a | b,
                                _ => a ^ b,
                            };
                            break;
                        }

                    case >= 0x40 and <= 0x57:
                        {
                            var x = v[U8()];
                            var (b, to) = Two(op & 3);
                            var yes = ((op - 0x40) >> 2) switch
                            {
                                0 => x < b,
                                1 => x <= b,
                                2 => x > b,
                                3 => x >= b,
                                4 => x == b,
                                _ => x != b,
                            };
                            if (yes)
                            {
                                Jump(to);
                            }

                            break;
                        }

                    case >= 0x58 and <= 0x5f:
                        {
                            var x = v[U8()];
                            var to = Any((op & 1) != 0);
                            var kind = (op - 0x58) >> 1;
                            if ((kind & 1) == 0 ? x == 0 : x != 0)
                            {
                                if (kind >= 2)
                                {
                                    Push(ip);
                                }

                                Jump(to);
                            }

                            break;
                        }

                    case >= 0x60 and <= 0x67:
                        {
                            var x = Any((op & 1) != 0);
                            Seek((op - 0x60) >> 1, x);
                            break;
                        }

                    case 0x68:
                    case 0x69:
                        Print(Str(Any((op & 1) != 0)));
                        break;
                    case 0x6a:
                    case 0x6b:
                        {
                            var dest = U8();
                            v[dest] = Menu(Any((op & 1) != 0));
                            break;
                        }

                    case >= 0x6c and <= 0x7f:
                        {
                            var (a, b) = op is >= 0x70 and <= 0x77
                                ? (Any((op & 2) != 0), Imm((op & 1) != 0, op < 0x74 ? 1 : 2))
                                : Two(op & 3);
                            if (op is >= 0x6c and <= 0x6f)
                            {
                                Data(PatchAt(a, b), true);
                            }
                            else if (op >= 0x7c)
                            {
                                Data(PatchAt(a, b), false);
                            }
                            else
                            {
                                Fill(a, b, op < 0x74 ? 1 : op < 0x78 ? 2 : 4);
                            }

                            break;
                        }

                    case 0x80:
                        _locked = true;
                        break;
                    case 0x81:
                        _locked = false;
                        break;
                    case 0x82:
                        SetLength(_ptr);
                        break;
                    case 0x83:
                        {
                            var n = v[U8()];
                            var at = (ulong)ip + (4UL * n);
                            if (at > uint.MaxValue)
                            {
                                throw Fail("a jump table points outside the patch");
                            }

                            Jump(PatchValue((uint)at, 4));
                            break;
                        }

                    case 0x84:
                    case 0x85:
                        {
                            var dest = U8();
                            v[dest] = Any((op & 1) != 0);
                            break;
                        }

                    case 0x86:
                    case 0x87:
                        {
                            var dest = U8();
                            v[dest] = IpsPatch(Any((op & 1) != 0));
                            break;
                        }

                    case >= 0x88 and <= 0x8b:
                        {
                            var (pos, val) = Two(op & 3);
                            st[StackIndex(pos)] = val;
                            break;
                        }

                    case 0x8c:
                    case 0x8d:
                        {
                            var dest = U8();
                            v[dest] = st[StackIndex(Any((op & 1) != 0))];
                            break;
                        }

                    case 0x8e:
                    case 0x8f:
                        Resize(st.Count + (long)(int)Any((op & 1) != 0));
                        break;
                    case 0x90:
                    case 0x91:
                        {
                            var x = v[U8()];
                            if ((op == 0x90) == (x == 0))
                            {
                                if (st.Count == 0)
                                {
                                    return 0;
                                }

                                Jump(Pop());
                            }

                            break;
                        }

                    case 0x92:
                        Push(_ptr);
                        break;
                    case 0x93:
                        {
                            var x = Pop();
                            if (!_locked)
                            {
                                _ptr = x;
                            }

                            break;
                        }

                    case >= 0x94 and <= 0x97:
                        {
                            var dest = U8();
                            var (addr, length) = Two(op & 3);
                            if (depth >= MaxDepth)
                            {
                                throw Fail("patches are nested more than " + MaxDepth + " deep");
                            }

                            Charge(length);
                            var child = PatchAt(addr, length).ToArray();
                            v[dest] = Run(child, depth + 1);
                            break;
                        }

                    case 0x98:
                    case 0x99:
                    case 0x9a:
                    case 0x9c:
                    case 0x9d:
                    case 0x9e:
                        {
                            var size = 1 << (op & 3);
                            var dest = U8();
                            var addr = U8();
                            v[dest] = PatchValue(v[addr], size);
                            if (dest != addr)
                            {
                                v[addr] = unchecked(v[addr] + (op < 0x9b ? (uint)size : (uint)-size));
                            }

                            break;
                        }

                    case 0x9b:
                        v[U8()]++;
                        break;
                    case 0x9f:
                        v[U8()]--;
                        break;
                    case 0xa0:
                    case 0xa1:
                        Append(Str(Any((op & 1) != 0)));
                        break;
                    case 0xa2:
                    case 0xa3:
                        {
                            var cp = Any((op & 1) != 0);
                            if (cp > 0x10ffff || !Rune.IsValid((int)cp))
                            {
                                throw Fail("a script added a character that does not exist");
                            }

                            Append(char.ConvertFromUtf32((int)cp));
                            break;
                        }

                    case 0xa4:
                    case 0xa5:
                        Append(Any((op & 1) != 0).ToString(System.Globalization.CultureInfo.InvariantCulture));
                        break;
                    case 0xa6:
                        Print(msg.ToString());
                        msg.Clear();
                        msgFull = false;
                        break;
                    case 0xa7:
                        msg.Clear();
                        msgFull = false;
                        break;
                    case 0xa8:
                    case 0xa9:
                        Resize(Any((op & 1) != 0));
                        break;
                    case 0xaa:
                        v[U8()] = (uint)st.Count;
                        break;
                    case 0xab:
                        {
                            var f = U8();
                            var dest = U8();
                            var src = (f & 0x80) != 0 ? v[U8()] : Word();
                            var count = f & 31;
                            if (count == 0)
                            {
                                count = (int)(v[U8()] & 31);
                            }

                            v[dest] = ((f >> 5) & 3) switch
                            {
                                0 => src << count,
                                1 => src >> count,
                                2 => BitOperations.RotateLeft(src, count),
                                _ => (uint)((int)src >> count),
                            };
                            break;
                        }

                    case 0xaf:
                        {
                            var dest = U8();
                            v[dest] = v[(byte)v[U8()]];
                            break;
                        }

                    case >= 0xb0 and <= 0xbf:
                        {
                            var r = U8();
                            var c = U8();
                            var (a, b) = Two(op & 3);
                            switch ((op - 0xb0) >> 2)
                            {
                                case 0:
                                    {
                                        var sum = a + b;
                                        var carry = sum < a;
                                        if (r != c)
                                        {
                                            v[r] = sum;
                                        }

                                        if (carry)
                                        {
                                            v[c]++;
                                        }

                                        break;
                                    }

                                case 1:
                                    {
                                        var diff = a - b;
                                        var borrow = a < b;
                                        if (r != c)
                                        {
                                            v[r] = diff;
                                        }

                                        if (borrow)
                                        {
                                            v[c]--;
                                        }

                                        break;
                                    }

                                case 2:
                                    {
                                        var p = (ulong)a * b;
                                        if (r == c)
                                        {
                                            v[r] = (uint)(p >> 32);
                                        }
                                        else
                                        {
                                            v[r] = (uint)p;
                                            v[c] = (uint)(p >> 32);
                                        }

                                        break;
                                    }

                                default:
                                    {
                                        var acc = (((ulong)v[c] << 32) | v[r]) + ((ulong)a * b);
                                        if (r == c)
                                        {
                                            v[r] = (uint)acc;
                                        }
                                        else
                                        {
                                            v[r] = (uint)acc;
                                            v[c] = (uint)(acc >> 32);
                                        }

                                        break;
                                    }
                            }

                            break;
                        }

                    default:
                        throw Fail("the script uses an instruction that does not exist (0x" + op.ToString("x2", System.Globalization.CultureInfo.InvariantCulture) + ")");
                }
            }
        }

        private static string Clean(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var ch in s)
            {
                if (ch == '\n' || !char.IsControl(ch))
                {
                    sb.Append(ch);
                }
            }

            return sb.ToString();
        }

        private uint FileValue(uint pos, int size)
        {
            if ((ulong)pos + (ulong)size > (ulong)_len)
            {
                throw new BspReadPastGameException();
            }

            uint r = 0;
            for (var i = 0; i < size; i++)
            {
                r |= (uint)_buf[pos + i] << (8 * i);
            }

            return r;
        }

        private void Advance(int size)
        {
            if (!_locked)
            {
                _ptr = unchecked(_ptr + (uint)size);
            }
        }

        private void SetLength(uint n)
        {
            if (n > MaxBuffer)
            {
                throw Fail("the game grew past 64 MB");
            }

            _sha = null;
            if (n > _buf.Length)
            {
                Array.Resize(ref _buf, (int)Math.Min(MaxBuffer, Math.Max(n, (long)_buf.Length * 2)));
            }

            if (n > _len)
            {
                Charge(n - (uint)_len);
                Array.Clear(_buf, _len, (int)n - _len);
            }

            _len = (int)n;
        }

        /// <summary>The bytes [pos, pos + n) of the game for writing: grows (zero-filled) first and forgets the cached hash.</summary>
        private Span<byte> Window(ulong pos, ulong n)
        {
            if (n == 0)
            {
                return default;
            }

            var end = pos + n;
            if (end > MaxBuffer)
            {
                throw Fail("the game grew past 64 MB");
            }

            Charge(n);

            if (end > (ulong)_len)
            {
                SetLength((uint)end);
            }

            _sha = null;
            return _buf.AsSpan((int)pos, (int)n);
        }

        private void WriteValue(uint value, int size)
        {
            var w = Window(_ptr, (ulong)size);
            for (var i = 0; i < size; i++)
            {
                w[i] = (byte)(value >> (8 * i));
            }

            Advance(size);
        }

        private void Fill(uint count, uint value, int size)
        {
            var total = (ulong)count * (ulong)size;
            var w = Window(_ptr, total);
            for (var i = 0; i < w.Length; i++)
            {
                w[i] = (byte)(value >> (8 * (i % size)));
            }

            if (!_locked)
            {
                _ptr = unchecked(_ptr + (uint)total);
            }
        }

        private void Data(ReadOnlySpan<byte> data, bool xor)
        {
            var w = Window(_ptr, (ulong)data.Length);
            for (var i = 0; i < data.Length; i++)
            {
                w[i] = xor ? (byte)(w[i] ^ data[i]) : data[i];
            }

            Advance(data.Length);
        }

        private void Seek(int kind, uint x)
        {
            if (_locked)
            {
                return;
            }

            switch (kind)
            {
                case 0:
                    _ptr = x;
                    break;
                case 1:
                    _ptr = (ulong)_ptr + x > uint.MaxValue ? throw Fail("a seek went past the largest position") : _ptr + x;
                    break;
                case 2:
                    _ptr = x > _ptr ? throw Fail("a seek went before the start of the game") : _ptr - x;
                    break;
                default:
                    _ptr = x > (uint)_len ? throw Fail("a seek went before the start of the game") : (uint)_len - x;
                    break;
            }
        }

        private byte[] ShaOfBuffer()
        {
            if (_sha is null)
            {
                Charge((ulong)_len);
                _sha = Convert.FromHexString(RomHashes.Sha1Hex(_buf.AsSpan(0, _len)));
            }

            return _sha;
        }

    }
}
