using Tallgrass.Core;

namespace Tallgrass.Player.Libretro;

/// <summary>
/// Task V19-2: the comfort switches' write path into the running game's RAM, over the same memory-map regions the live reader reads
/// (<see cref="LibretroGameMemory.Regions"/>). Only ComfortRuntime is given one; it never touches the ROM file or a save file.
/// </summary>
public sealed class LibretroMemoryWriter(IReadOnlyList<LibretroMemoryRegion> regions) : IGameMemoryWriter
{
    public unsafe bool TryWrite(uint address, ReadOnlySpan<byte> source)
    {
        foreach (var r in regions)
        {
            if (address >= r.Start && address + (ulong)source.Length <= r.Start + r.Length)
            {
                source.CopyTo(new Span<byte>((void*)(r.Host + (nint)(address - r.Start)), source.Length));
                return true;
            }
        }

        return false;
    }
}
