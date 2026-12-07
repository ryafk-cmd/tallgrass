using Tallgrass.Core;

namespace Tallgrass.Player.Libretro;

/// <summary>One range of system addresses from the core's memory map, and where it lives in the core's memory.</summary>
public readonly record struct LibretroMemoryRegion(ulong Start, ulong Length, nint Host);

/// <summary>
/// Task V14-1a: the running game's memory for the live game reader, over the core's own memory map
/// (SET_MEMORY_MAPS), falling back to RETRO_MEMORY_SYSTEM_RAM at the system's work-RAM address. Read-only: the
/// core's memory is only ever viewed as a ReadOnlySpan and copied out; this class has no write path.
/// </summary>
public sealed class LibretroGameMemory : IReadOnlyGameMemory
{
    private readonly LibretroMemoryRegion[] regions;

    private LibretroGameMemory(LibretroMemoryRegion[] regions) => this.regions = regions;

    /// <summary>Work RAM's system address when a core gives no memory map: GB/GBC WRAM at 0xC000 (bank 1 follows
    /// bank 0, so 0xD000 reads bank 1). Null elsewhere: mGBA's GBA SYSTEM_RAM is only 0x8000 bytes (not the 256 KiB
    /// EWRAM), so GBA reads go through the memory map alone (mGBA sends IWRAM 0x03000000 and EWRAM 0x02000000).
    /// DS (V14-1b): the legacy melonDS sends no memory map; its SYSTEM_RAM is the 4 MiB main RAM at 0x02000000. melonDS DS
    /// (V200-27) sends main RAM at 0x02000000 in its map, so <see cref="Merge"/> adds no second copy.</summary>
    public static uint? SystemRamBase(GameSystem system) => system switch
    {
        GameSystem.GameBoy or GameSystem.GameBoyColor => 0xC000,
        GameSystem.NintendoDS => 0x02000000,
        _ => null,
    };

    public static LibretroGameMemory For(LibretroCore core, GameSystem system)
    {
        ArgumentNullException.ThrowIfNull(core);
        var ram = core.SystemRam() is { Host: not 0 } r ? new LibretroMemoryRegion(0, (ulong)r.Size, r.Host) : (LibretroMemoryRegion?)null;
        return new LibretroGameMemory(Merge(core.MemoryMapRegions, system, ram));
    }

    /// <summary>The core's map, then SYSTEM_RAM (<paramref name="systemRam"/>; its Start is ignored) at the system's work-RAM
    /// base. V200-27 B3: for DS, not when a map region already starts at that base (melonDS DS), so main RAM is one region.</summary>
    internal static LibretroMemoryRegion[] Merge(IReadOnlyList<LibretroMemoryRegion> map, GameSystem system, LibretroMemoryRegion? systemRam)
    {
        var list = map.ToList();
        if (SystemRamBase(system) is { } ramBase && systemRam is { } ram
            && !(system == GameSystem.NintendoDS && map.Any(m => m.Start == ramBase)))
        {
            list.Add(ram with { Start = ramBase });
        }

        return [.. list];
    }

    public IReadOnlyList<LibretroMemoryRegion> Regions => regions;

    public unsafe bool TryRead(uint address, Span<byte> destination)
    {
        foreach (var r in regions)
        {
            if (address >= r.Start && address + (ulong)destination.Length <= r.Start + r.Length)
            {
                new ReadOnlySpan<byte>((void*)(r.Host + (nint)(address - r.Start)), destination.Length).CopyTo(destination);
                return true;
            }
        }

        return false;
    }
}
