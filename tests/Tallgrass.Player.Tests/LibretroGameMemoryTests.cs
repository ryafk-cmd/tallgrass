using Tallgrass.Core;
using Tallgrass.Player.Libretro;
using Xunit;

namespace Tallgrass.Player.Tests;

/// <summary>Task V200-27 B3: melonDS DS sends main RAM at 0x02000000 in its memory map, so SYSTEM_RAM is not added a second time;
/// the legacy melonDS sends no map and still reads main RAM through SYSTEM_RAM. Pure (no core, no native memory read).</summary>
public sealed class LibretroGameMemoryTests
{
    private static readonly LibretroMemoryRegion Ram = new(0, 0x400000, 0x1000);

    [Fact]
    public void DsMemoryMapNoDuplicate()
    {
        LibretroMemoryRegion[] map = [new(0x02000000, 0x400000, 0x1000), new(0x01000000, 0x8000, 0x9000), new(0x027E0000, 0x4000, 0xA000)];
        var merged = LibretroGameMemory.Merge(map, GameSystem.NintendoDS, Ram);
        Assert.Equal(map, merged);
        Assert.Single(merged, r => r.Start == 0x02000000);
    }

    [Fact]
    public void LegacyDsStillUsesSystemRam()
    {
        var merged = LibretroGameMemory.Merge([], GameSystem.NintendoDS, Ram);
        Assert.Equal([new LibretroMemoryRegion(0x02000000, 0x400000, 0x1000)], merged);
        Assert.Empty(LibretroGameMemory.Merge([], GameSystem.NintendoDS, null));
    }

    [Fact]
    public void GameBoyKeepsSystemRamAfterItsMap()
    {
        LibretroMemoryRegion[] map = [new(0xC000, 0x1000, 0x5000)];
        var merged = LibretroGameMemory.Merge(map, GameSystem.GameBoyColor, new LibretroMemoryRegion(0, 0x8000, 0x7000));
        Assert.Equal([map[0], new LibretroMemoryRegion(0xC000, 0x8000, 0x7000)], merged);
    }
}
