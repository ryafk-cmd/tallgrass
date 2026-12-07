namespace Tallgrass.Core;

/// <summary>
/// Task V14-1a: the running game's memory as the live game reader sees it. Read-only by design: the one
/// method copies bytes OUT of the emulated system into a buffer the caller owns; nothing here can change game
/// memory. The Player implements it over the libretro memory map (LibretroGameMemory); tests use a byte array.
/// </summary>
public interface IReadOnlyGameMemory
{
    /// <summary>Copies destination.Length bytes starting at a system address (e.g. 0xD163 on Game Boy,
    /// 0x02024400 on GBA) into destination. False, with destination untouched, if the range isn't mapped.</summary>
    bool TryRead(uint address, Span<byte> destination);
}

/// <summary>
/// Task V19-2: the one way a comfort switch changes the running game: it writes bytes into the emulated system's RAM, never into
/// the ROM file or a save file. Kept apart from <see cref="IReadOnlyGameMemory"/> so the live reader, the panels and the trackers
/// can never write; only <see cref="ComfortRuntime"/> is handed one.
/// </summary>
public interface IGameMemoryWriter
{
    /// <summary>Copies source into the system's RAM at a system address. False, with nothing written, if the whole range isn't mapped.</summary>
    bool TryWrite(uint address, ReadOnlySpan<byte> source);
}

/// <summary>A flat byte array seen at a base address: tests, and any core that only exposes SYSTEM_RAM.</summary>
public sealed class ByteArrayGameMemory(uint baseAddress, byte[] bytes) : IReadOnlyGameMemory, IGameMemoryWriter
{
    public bool TryWrite(uint address, ReadOnlySpan<byte> source)
    {
        if (address < baseAddress || (long)address - baseAddress + source.Length > bytes.Length)
        {
            return false;
        }

        source.CopyTo(bytes.AsSpan((int)(address - baseAddress)));
        return true;
    }

    public bool TryRead(uint address, Span<byte> destination)
    {
        if (address < baseAddress || (long)address - baseAddress + destination.Length > bytes.Length)
        {
            return false;
        }

        bytes.AsSpan((int)(address - baseAddress), destination.Length).CopyTo(destination);
        return true;
    }
}

/// <summary>Task V19-6 (L4): lets a writer touch only listed address ranges, so a comfort switch can never reach cartridge save memory even if
/// a map file holds a wrong address. A write that is not wholly inside one range is refused and nothing is written.</summary>
public sealed class RangeLimitedMemoryWriter(IGameMemoryWriter inner, IReadOnlyList<(uint Start, uint Length)> allowed) : IGameMemoryWriter
{
    /// <summary>GBA work RAM: EWRAM 0x02000000-0x0203FFFF and IWRAM 0x03000000-0x03007FFF (cartridge SRAM/flash is 0x0E000000 and is never in here).</summary>
    public static readonly IReadOnlyList<(uint Start, uint Length)> GbaWorkRam = [(0x02000000, 0x40000), (0x03000000, 0x8000)];

    public bool TryWrite(uint address, ReadOnlySpan<byte> source)
    {
        foreach (var (start, length) in allowed)
        {
            if (address >= start && (ulong)address + (ulong)source.Length <= (ulong)start + length)
            {
                return inner.TryWrite(address, source);
            }
        }

        return false;
    }
}
