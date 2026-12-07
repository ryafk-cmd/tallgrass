using System.Buffers.Binary;

namespace Tallgrass.Core;

/// <summary>Task V16-2: reads a Game Boy's work RAM out of a SameBoy save state through its BESS footer (the "Best Effort
/// Save State" format SameBoy appends to every state). SameBoy's two-Game-Boy link has no memory map and no SYSTEM_RAM
/// (knowledge/link.md), but retro_serialize writes Game Boy 1's state then Game Boy 2's, each ending in its own BESS
/// footer, so the live map (wCurMap etc.) is read from there. Layout per BESS.md: the last 8 bytes of a state are the
/// offset of its first block (u32, from the state's start) and "BESS"; blocks are id(4) + length(u32) + contents; the CORE
/// block holds FF00-FF7F at 0x18 and the RAM buffer's size and offset at 0x98 / 0x9C.</summary>
public static class BessState
{
    private const int CoreRegisters = 0x18;
    private const int CoreRamSize = 0x98;
    private const int CoreRamOffset = 0x9C;
    private const int CoreMinLength = 0xA0;

    /// <summary>Where one Game Boy's work RAM sits in the state, and the WRAM bank selected at D000 (SVBK).</summary>
    public sealed record WramView(int Start, int Size, int Bank);

    /// <summary>The work RAM of each Game Boy found in <paramref name="state"/>, in order (one entry per state).</summary>
    public static IReadOnlyList<WramView> FindWram(ReadOnlySpan<byte> state)
    {
        var found = new List<WramView>();
        var start = 0;
        var from = 0;
        while (from <= state.Length - 4)
        {
            var hit = state[from..].IndexOf("BESS"u8);
            if (hit < 0)
            {
                break;
            }

            var p = from + hit;
            from = p + 1;
            if (p - start < 8)
            {
                continue;
            }

            var first = start + (int)BinaryPrimitives.ReadUInt32LittleEndian(state[(p - 4)..]);
            if (first < start || first + 8 > p - 4 || TryParse(state, first, p - 4, start) is not { } view)
            {
                continue; // "BESS" inside the native state data, not a footer
            }

            found.Add(view);
            start = p + 4;
            from = start;
        }

        return found;
    }

    /// <summary>Reads <paramref name="length"/> bytes at a work-RAM <paramref name="address"/> (C000-DFFF, or its E000 echo)
    /// of Game Boy <paramref name="gameBoy"/> (0 or 1). Null when the state has no such Game Boy or the range is outside WRAM.</summary>
    public static byte[]? ReadWram(ReadOnlySpan<byte> state, int gameBoy, int address, int length)
    {
        var views = FindWram(state);
        if (gameBoy < 0 || gameBoy >= views.Count || length <= 0)
        {
            return null;
        }

        var v = views[gameBoy];
        if (address is >= 0xE000 and < 0xFE00)
        {
            address -= 0x2000;
        }

        if (address < 0xC000 || address + length > 0xE000 || (address < 0xD000 && address + length > 0xD000))
        {
            return null; // not in work RAM, or across the C000/D000 bank line
        }

        var offset = address < 0xD000 ? address - 0xC000 : (v.Bank * 0x1000) + (address - 0xD000);
        return offset + length > v.Size ? null : state.Slice(v.Start + offset, length).ToArray();
    }

    /// <summary>Game Boy <paramref name="gameBoy"/>'s C000-DFFF as the CPU sees it now (bank 0, then the selected D000
    /// bank), for <see cref="ByteArrayGameMemory"/> at 0xC000 and the live reader. Null when there is no such Game Boy.</summary>
    public static byte[]? FlatWram(ReadOnlySpan<byte> state, int gameBoy)
    {
        var low = ReadWram(state, gameBoy, 0xC000, 0x1000);
        var high = ReadWram(state, gameBoy, 0xD000, 0x1000);
        return low is null || high is null ? null : [.. low, .. high];
    }

    private static WramView? TryParse(ReadOnlySpan<byte> state, int at, int end, int stateStart)
    {
        while (at + 8 <= end)
        {
            var id = state.Slice(at, 4);
            var len = (int)BinaryPrimitives.ReadUInt32LittleEndian(state[(at + 4)..]);
            var body = at + 8;
            if (len < 0 || body + len > end)
            {
                return null;
            }

            if (id.SequenceEqual("CORE"u8))
            {
                if (len < CoreMinLength)
                {
                    return null;
                }

                var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(state[(body + CoreRamSize)..]);
                var offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(state[(body + CoreRamOffset)..]);
                var svbk = state[body + CoreRegisters + 0x70] & 7;
                // DMG has 8 KiB (one D000 bank); CGB has 32 KiB and SVBK picks the D000 bank (0 means 1).
                var bank = size > 0x2000 ? Math.Max(1, svbk) : 1;
                var ramStart = stateStart + offset;
                return size < 0x2000 || offset < 0 || ramStart + size > end ? null : new WramView(ramStart, size, bank);
            }

            if (id.SequenceEqual("END "u8))
            {
                return null;
            }

            at = body + len;
        }

        return null;
    }
}
